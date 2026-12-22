using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using DesktopPocket.Models;
using Microsoft.Win32;

namespace DesktopPocket.Services
{
    public class UpdateManifest
    {
        public string Version { get; set; }
        public string PackagePath { get; set; }
        public string Summary { get; set; }
        public List<string> Improvements { get; set; }
        public List<string> Fixes { get; set; }
    }

    public class UpdatePreferences
    {
        public string SkippedVersion { get; set; }
        public string DismissedDate { get; set; }
    }

    public class UiPreferences
    {
        public string ThemeMode { get; set; }
        public bool? AutoAbsorbDuplicates { get; set; }
    }

    public class InstallPreferences
    {
        public string InstallDir { get; set; }
    }

    public class UpdateCheckResult
    {
        public bool HasUpdate { get; set; }
        public bool SuppressedByPreference { get; set; }
        public string CurrentVersion { get; set; }
        public UpdateManifest Manifest { get; set; }
    }

    public class DuplicateSweepResult
    {
        public int AbsorbedCount { get; set; }
        public List<PocketGroup> AffectedGroups { get; set; }
        public List<string> PermissionDeniedPaths { get; set; }

        public DuplicateSweepResult()
        {
            AffectedGroups = new List<PocketGroup>();
            PermissionDeniedPaths = new List<string>();
        }
    }

    public static class PocketStorageService
    {
        private static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DesktopPocket");

        private static readonly string ConfigFilePath = Path.Combine(AppDataDir, "pockets.json");
        private static readonly string CategoriesFilePath = Path.Combine(AppDataDir, "categories.json");
        private static readonly string UpdatePrefsFilePath = Path.Combine(AppDataDir, "update_prefs.json");
        private static readonly string UiPrefsFilePath = Path.Combine(AppDataDir, "ui_prefs.json");
        private static readonly string InstallPrefsFilePath = Path.Combine(AppDataDir, "install_prefs.json");
        private static readonly string DefaultUpdateManifestPath = "https://raw.githubusercontent.com/MHY634415/DesktopPocket/main/version.json";
        private static readonly string VaultDir = Path.Combine(AppDataDir, "Vault");
        public static readonly string InstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Programs\DesktopPocket");
        public static readonly string InstalledExePath = Path.Combine(InstallDir, "DesktopPocket.exe");

        public static string GetAppVersionString()
        {
            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v == null)
            {
                return "v1.0.0";
            }
            return string.Format("v{0}.{1}.{2}", v.Major, v.Minor, v.Build);
        }

        public static string GetRawAppVersionString()
        {
            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v == null)
            {
                return "1.0.0";
            }
            return string.Format("{0}.{1}.{2}", v.Major, v.Minor, v.Build);
        }

        public static UpdateCheckResult CheckForUpdates(bool isAutoCheck)
        {
            UpdateCheckResult result = new UpdateCheckResult
            {
                HasUpdate = false,
                CurrentVersion = GetRawAppVersionString()
            };

            string manifestPath = DefaultUpdateManifestPath;
            string customSourceFile = Path.Combine(AppDataDir, "update_source.txt");
            if (File.Exists(customSourceFile))
            {
                string custom = (File.ReadAllText(customSourceFile, Encoding.UTF8) ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(custom))
                {
                    manifestPath = custom;
                }
            }

            try
            {
                string json = ReadManifestText(manifestPath);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return result;
                }

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                UpdateManifest manifest = serializer.Deserialize<UpdateManifest>(json);
                if (manifest == null || string.IsNullOrWhiteSpace(manifest.Version) || string.IsNullOrWhiteSpace(manifest.PackagePath))
                {
                    return result;
                }

                bool isRemotePkg = IsHttpUrl(manifest.PackagePath);
                if (!isRemotePkg && !File.Exists(manifest.PackagePath))
                {
                    return result;
                }

                Version currentVer = new Version(result.CurrentVersion);
                Version remoteVer = new Version(manifest.Version.Trim().TrimStart('v', 'V'));
                if (remoteVer <= currentVer)
                {
                    return result;
                }

                result.HasUpdate = true;
                result.Manifest = manifest;

                if (isAutoCheck)
                {
                    UpdatePreferences prefs = LoadUpdatePreferences();
                    string today = DateTime.Today.ToString("yyyy-MM-dd");
                    if (string.Equals(prefs.SkippedVersion, manifest.Version, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(prefs.DismissedDate, today, StringComparison.OrdinalIgnoreCase))
                    {
                        result.SuppressedByPreference = true;
                    }
                }

                return result;
            }
            catch
            {
                return result;
            }
        }

        public static bool IsHttpUrl(string path)
        {
            return !string.IsNullOrEmpty(path) &&
                   (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    path.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
        }

        private static void EnsureTls12()
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            }
            catch
            {
            }
        }

        private static string ReadManifestText(string manifestPath)
        {
            if (IsHttpUrl(manifestPath))
            {
                EnsureTls12();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(manifestPath);
                req.Method = "GET";
                req.Timeout = 5000;
                req.ReadWriteTimeout = 5000;
                req.UserAgent = "DesktopPocket-Updater";
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream stream = resp.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }

            if (File.Exists(manifestPath))
            {
                return File.ReadAllText(manifestPath, Encoding.UTF8);
            }
            return string.Empty;
        }

        public static string DownloadUpdatePackage(string packageUrl)
        {
            EnsureTls12();
            string tempFile = Path.Combine(Path.GetTempPath(), "DesktopPocket_update.exe");
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
            using (WebClient client = new WebClient())
            {
                client.Headers.Add("User-Agent", "DesktopPocket-Updater");
                client.DownloadFile(packageUrl, tempFile);
            }
            FileInfo info = new FileInfo(tempFile);
            if (!info.Exists || info.Length < 1024)
            {
                throw new InvalidOperationException("下载的更新包不完整或无效。");
            }
            return tempFile;
        }

        private static UpdatePreferences LoadUpdatePreferences()
        {
            try
            {
                if (!File.Exists(UpdatePrefsFilePath))
                {
                    return new UpdatePreferences();
                }
                string json = File.ReadAllText(UpdatePrefsFilePath, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                return serializer.Deserialize<UpdatePreferences>(json) ?? new UpdatePreferences();
            }
            catch
            {
                return new UpdatePreferences();
            }
        }

        private static void SaveUpdatePreferences(UpdatePreferences prefs)
        {
            EnsureDirectories();
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            File.WriteAllText(UpdatePrefsFilePath, serializer.Serialize(prefs ?? new UpdatePreferences()), Encoding.UTF8);
        }

        public static void SkipUpdateVersion(string version)
        {
            UpdatePreferences prefs = LoadUpdatePreferences();
            prefs.SkippedVersion = version;
            SaveUpdatePreferences(prefs);
        }

        public static void DismissUpdateToday()
        {
            UpdatePreferences prefs = LoadUpdatePreferences();
            prefs.DismissedDate = DateTime.Today.ToString("yyyy-MM-dd");
            SaveUpdatePreferences(prefs);
        }

        public static DateTime SuppressAutoAbsorbUntilUtc = DateTime.MinValue;

        private static UiPreferences LoadUiPreferences()
        {
            try
            {
                if (!File.Exists(UiPrefsFilePath))
                {
                    return new UiPreferences();
                }
                string json = File.ReadAllText(UiPrefsFilePath, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                return serializer.Deserialize<UiPreferences>(json) ?? new UiPreferences();
            }
            catch
            {
                return new UiPreferences();
            }
        }

        private static void SaveUiPreferences(UiPreferences prefs)
        {
            EnsureDirectories();
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            File.WriteAllText(UiPrefsFilePath, serializer.Serialize(prefs ?? new UiPreferences()), Encoding.UTF8);
        }

        public static string LoadThemeMode()
        {
            UiPreferences prefs = LoadUiPreferences();
            if (!string.IsNullOrEmpty(prefs.ThemeMode))
            {
                return prefs.ThemeMode;
            }
            return "System";
        }

        public static void SaveThemeMode(string themeMode)
        {
            UiPreferences prefs = LoadUiPreferences();
            prefs.ThemeMode = string.IsNullOrEmpty(themeMode) ? "System" : themeMode;
            SaveUiPreferences(prefs);
        }

        public static bool LoadAutoAbsorbDuplicates()
        {
            UiPreferences prefs = LoadUiPreferences();
            if (prefs.AutoAbsorbDuplicates.HasValue)
            {
                return prefs.AutoAbsorbDuplicates.Value;
            }
            return true;
        }

        public static void SaveAutoAbsorbDuplicates(bool enabled)
        {
            UiPreferences prefs = LoadUiPreferences();
            prefs.AutoAbsorbDuplicates = enabled;
            SaveUiPreferences(prefs);
        }

        public static string NormalizeShortcutBaseName(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName))
            {
                return string.Empty;
            }

            string name = rawName.Trim();
            string ext = Path.GetExtension(name);
            if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase))
            {
                name = Path.GetFileNameWithoutExtension(name);
            }

            while (true)
            {
                string updated = Regex.Replace(name, @"\s*(\(\d+\)|\（\d+\）|-\s*副本|-\s*Shortcut)$", string.Empty, RegexOptions.IgnoreCase).Trim();
                if (string.Equals(updated, name, StringComparison.Ordinal))
                {
                    break;
                }
                name = updated;
            }
            return name;
        }

        public static PocketItem FindMatchingManagedShortcut(string desktopFilePath, List<PocketGroup> groups, out PocketGroup matchedGroup)
        {
            matchedGroup = null;
            if (string.IsNullOrEmpty(desktopFilePath) || groups == null || !File.Exists(desktopFilePath))
            {
                return null;
            }

            string fileName = Path.GetFileName(desktopFilePath);
            if (string.IsNullOrEmpty(fileName) || fileName.StartsWith("DesktopPocket", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string ext = (Path.GetExtension(desktopFilePath) ?? string.Empty).ToLowerInvariant();
            if (ext != ".lnk" && ext != ".url")
            {
                return null;
            }

            string newBaseName = NormalizeShortcutBaseName(fileName);
            string newTarget = ext == ".lnk" ? ClassifierService.ResolveShortcutTarget(desktopFilePath) : string.Empty;

            foreach (PocketGroup group in groups)
            {
                if (group == null || group.Items == null)
                {
                    continue;
                }

                foreach (PocketItem item in group.Items)
                {
                    if (item == null || string.IsNullOrEmpty(item.EffectivePath))
                    {
                        continue;
                    }

                    string itemExt = (Path.GetExtension(item.EffectivePath) ?? string.Empty).ToLowerInvariant();
                    if (itemExt != ".lnk" && itemExt != ".url")
                    {
                        continue;
                    }

                    // 规则 1：真实目标程序路径一致
                    if (ext == ".lnk" && itemExt == ".lnk" && !string.IsNullOrEmpty(newTarget))
                    {
                        string existingTarget = ClassifierService.ResolveShortcutTarget(item.EffectivePath);
                        if (!string.IsNullOrEmpty(existingTarget) &&
                            string.Equals(newTarget, existingTarget, StringComparison.OrdinalIgnoreCase))
                        {
                            matchedGroup = group;
                            return item;
                        }
                    }

                    // 规则 2：去除 (2)/(3)/副本 后的基础名称一致
                    if (!string.IsNullOrEmpty(newBaseName))
                    {
                        string displayBase = NormalizeShortcutBaseName(item.DisplayName);
                        string origBase = NormalizeShortcutBaseName(Path.GetFileName(item.OriginalPath ?? string.Empty));
                        if ((!string.IsNullOrEmpty(displayBase) && string.Equals(newBaseName, displayBase, StringComparison.OrdinalIgnoreCase)) ||
                            (!string.IsNullOrEmpty(origBase) && string.Equals(newBaseName, origBase, StringComparison.OrdinalIgnoreCase)))
                        {
                            matchedGroup = group;
                            return item;
                        }
                    }
                }
            }

            return null;
        }

        public static bool AbsorbDuplicateShortcut(string desktopFilePath, List<PocketGroup> groups, out PocketGroup affectedGroup)
        {
            bool permissionDenied;
            return AbsorbDuplicateShortcut(desktopFilePath, groups, out affectedGroup, out permissionDenied);
        }

        public static bool AbsorbDuplicateShortcut(string desktopFilePath, List<PocketGroup> groups, out PocketGroup affectedGroup, out bool permissionDenied)
        {
            affectedGroup = null;
            permissionDenied = false;
            if (DateTime.UtcNow < SuppressAutoAbsorbUntilUtc)
            {
                return false;
            }
            if (string.IsNullOrEmpty(desktopFilePath) || !File.Exists(desktopFilePath))
            {
                return false;
            }

            PocketGroup matchedGroup;
            PocketItem existingItem = FindMatchingManagedShortcut(desktopFilePath, groups, out matchedGroup);
            if (existingItem == null || matchedGroup == null)
            {
                return false;
            }

            try
            {
                EnsureDirectories();
                if (string.IsNullOrEmpty(existingItem.StoredPath))
                {
                    existingItem.StoredPath = GetUniqueDestinationPath(VaultDir, Path.GetFileName(desktopFilePath), false);
                }

                if (string.Equals(desktopFilePath, existingItem.StoredPath, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (File.Exists(existingItem.StoredPath))
                {
                    ClearReadOnlyAttributes(existingItem.StoredPath, false);
                }

                File.Copy(desktopFilePath, existingItem.StoredPath, true);
                ClearReadOnlyAttributes(desktopFilePath, false);
                File.Delete(desktopFilePath);

                IconExtractor.ClearCacheForPath(existingItem.StoredPath);
                existingItem.Icon = IconExtractor.GetIcon(existingItem.StoredPath);
                affectedGroup = matchedGroup;
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                permissionDenied = true;
                return false;
            }
            catch
            {
                return false;
            }
        }

        public static int SweepDesktopDuplicates(List<PocketGroup> groups, out List<PocketGroup> affectedGroups)
        {
            DuplicateSweepResult result = SweepDesktopDuplicatesDetailed(groups);
            affectedGroups = result.AffectedGroups;
            return result.AbsorbedCount;
        }

        public static DuplicateSweepResult SweepDesktopDuplicatesDetailed(List<PocketGroup> groups)
        {
            DuplicateSweepResult result = new DuplicateSweepResult();
            if (groups == null || groups.Count == 0)
            {
                return result;
            }

            HashSet<string> affectedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string[] desktopDirs = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };

            foreach (string dir in desktopDirs)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                {
                    continue;
                }

                string[] files;
                try
                {
                    files = Directory.GetFiles(dir);
                }
                catch
                {
                    continue;
                }

                foreach (string file in files)
                {
                    string ext = (Path.GetExtension(file) ?? string.Empty).ToLowerInvariant();
                    if (ext != ".lnk" && ext != ".url")
                    {
                        continue;
                    }

                    PocketGroup affected;
                    bool permissionDenied;
                    if (AbsorbDuplicateShortcut(file, groups, out affected, out permissionDenied))
                    {
                        result.AbsorbedCount++;
                        if (affected != null && affectedIds.Add(affected.Id))
                        {
                            result.AffectedGroups.Add(affected);
                        }
                    }
                    else if (permissionDenied)
                    {
                        result.PermissionDeniedPaths.Add(file);
                    }
                }
            }

            return result;
        }

        public static bool DeletePathsElevated(List<string> paths)
        {
            if (paths == null || paths.Count == 0)
            {
                return true;
            }

            List<string> existing = new List<string>();
            foreach (string p in paths)
            {
                if (!string.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p)))
                {
                    existing.Add(p);
                }
            }
            if (existing.Count == 0)
            {
                return true;
            }

            string tempScript = Path.Combine(Path.GetTempPath(), string.Format("DesktopPocket_ElevDel_{0}.ps1", Guid.NewGuid().ToString("N")));
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");
            foreach (string path in existing)
            {
                string escaped = path.Replace("'", "''");
                sb.AppendFormat("if (Test-Path -LiteralPath '{0}') {{\r\n", escaped);
                sb.AppendFormat("  $it = Get-Item -LiteralPath '{0}' -Force\r\n", escaped);
                sb.AppendLine("  if ($it) { $it.Attributes = 'Normal' }");
                sb.AppendFormat("  Remove-Item -LiteralPath '{0}' -Recurse -Force\r\n", escaped);
                sb.AppendLine("}");
            }
            sb.AppendFormat("Remove-Item -LiteralPath '{0}' -Force\r\n", tempScript.Replace("'", "''"));

            File.WriteAllText(tempScript, sb.ToString(), new UTF8Encoding(true));

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = string.Format("-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{0}\"", tempScript),
                    Verb = "runas",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process proc = Process.Start(psi);
                if (proc != null)
                {
                    proc.WaitForExit(15000);
                }
            }
            catch
            {
                try { if (File.Exists(tempScript)) File.Delete(tempScript); } catch { }
                return false;
            }

            foreach (string path in existing)
            {
                if (File.Exists(path) || Directory.Exists(path))
                {
                    return false;
                }
            }
            return true;
        }

        public static int FinishAbsorbPublicShortcutsElevated(List<string> deniedPaths, List<PocketGroup> groups, out List<PocketGroup> affectedGroups)
        {
            affectedGroups = new List<PocketGroup>();
            if (deniedPaths == null || deniedPaths.Count == 0 || groups == null)
            {
                return 0;
            }

            List<string> toDelete = new List<string>();
            List<PocketItem> matchedItems = new List<PocketItem>();
            List<PocketGroup> matchedGroups = new List<PocketGroup>();

            foreach (string path in deniedPaths)
            {
                if (!File.Exists(path))
                {
                    continue;
                }
                PocketGroup g;
                PocketItem item = FindMatchingManagedShortcut(path, groups, out g);
                if (item == null || g == null)
                {
                    continue;
                }
                try
                {
                    EnsureDirectories();
                    if (string.IsNullOrEmpty(item.StoredPath))
                    {
                        item.StoredPath = GetUniqueDestinationPath(VaultDir, Path.GetFileName(path), false);
                    }
                    if (File.Exists(item.StoredPath))
                    {
                        ClearReadOnlyAttributes(item.StoredPath, false);
                    }
                    File.Copy(path, item.StoredPath, true);
                    toDelete.Add(path);
                    matchedItems.Add(item);
                    matchedGroups.Add(g);
                }
                catch
                {
                }
            }

            if (toDelete.Count == 0)
            {
                return 0;
            }

            DeletePathsElevated(toDelete);

            int cleaned = 0;
            HashSet<string> affectedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < toDelete.Count; i++)
            {
                if (!File.Exists(toDelete[i]))
                {
                    cleaned++;
                    IconExtractor.ClearCacheForPath(matchedItems[i].StoredPath);
                    matchedItems[i].Icon = IconExtractor.GetIcon(matchedItems[i].StoredPath);
                    if (affectedIds.Add(matchedGroups[i].Id))
                    {
                        affectedGroups.Add(matchedGroups[i]);
                    }
                }
            }

            return cleaned;
        }

        public static PocketItem CopyPathToVault(string sourcePath, PocketGroup targetGroup)
        {
            EnsureDirectories();
            if (string.IsNullOrEmpty(sourcePath) || (!File.Exists(sourcePath) && !Directory.Exists(sourcePath)))
            {
                return null;
            }

            bool isDirectory = Directory.Exists(sourcePath);
            string destPath = GetUniqueDestinationPath(VaultDir, Path.GetFileName(sourcePath), isDirectory);
            if (isDirectory)
            {
                CopyDirectoryRecursive(sourcePath, destPath);
            }
            else
            {
                File.Copy(sourcePath, destPath, false);
            }

            PocketItem item = new PocketItem
            {
                DisplayName = isDirectory ? Path.GetFileName(sourcePath) : ClassifierService.GetFriendlyName(sourcePath),
                OriginalPath = sourcePath,
                StoredPath = destPath,
                ItemType = ClassifierService.GetItemType(destPath, isDirectory),
                IsManaged = true,
                Icon = IconExtractor.GetIcon(destPath)
            };

            targetGroup.Items.Add(item);
            return item;
        }

        public static List<string> LoadCustomCategories()
        {
            EnsureDirectories();
            try
            {
                if (File.Exists(CategoriesFilePath))
                {
                    string json = File.ReadAllText(CategoriesFilePath, Encoding.UTF8);
                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    List<string> list = serializer.Deserialize<List<string>>(json);
                    if (list != null)
                    {
                        return list;
                    }
                }
            }
            catch
            {
            }

            List<string> defaults = new List<string>(ClassifierService.DefaultCategories);
            SaveCustomCategories(defaults);
            return defaults;
        }

        public static void SaveCustomCategories(List<string> categories)
        {
            EnsureDirectories();
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            File.WriteAllText(CategoriesFilePath, serializer.Serialize(categories ?? new List<string>()), Encoding.UTF8);
        }

        public static List<string> ResetDefaultCategories()
        {
            List<string> defaults = new List<string>(ClassifierService.DefaultCategories);
            SaveCustomCategories(defaults);
            return defaults;
        }

        public static bool IsSystemDarkTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int)
                        {
                            return ((int)val) == 0;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static void EnsureDirectories()
        {
            if (!Directory.Exists(AppDataDir))
            {
                Directory.CreateDirectory(AppDataDir);
            }
            if (!Directory.Exists(VaultDir))
            {
                Directory.CreateDirectory(VaultDir);
            }
        }

        public static List<PocketGroup> LoadGroups()
        {
            EnsureDirectories();
            if (!File.Exists(ConfigFilePath))
            {
                return new List<PocketGroup>();
            }

            try
            {
                string json = File.ReadAllText(ConfigFilePath, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                List<PocketGroup> groups = serializer.Deserialize<List<PocketGroup>>(json);
                if (groups == null)
                {
                    return new List<PocketGroup>();
                }

                foreach (PocketGroup group in groups)
                {
                    if (group.Width < 120)
                    {
                        group.Width = 160;
                    }
                    if (group.Height < 140)
                    {
                        group.Height = 188;
                    }
                    if (group.Items == null)
                    {
                        group.Items = new List<PocketItem>();
                    }
                    foreach (PocketItem item in group.Items)
                    {
                        item.Icon = IconExtractor.GetIcon(item.EffectivePath);
                    }
                }
                return groups;
            }
            catch
            {
                return new List<PocketGroup>();
            }
        }

        public static void SaveGroups(List<PocketGroup> groups)
        {
            EnsureDirectories();
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            string json = serializer.Serialize(groups ?? new List<PocketGroup>());
            File.WriteAllText(ConfigFilePath, json, Encoding.UTF8);
        }

        public static PocketItem AddPathToGroup(string sourcePath, PocketGroup targetGroup)
        {
            EnsureDirectories();
            if (string.IsNullOrEmpty(sourcePath) || (!File.Exists(sourcePath) && !Directory.Exists(sourcePath)))
            {
                return null;
            }

            bool isDirectory = Directory.Exists(sourcePath);
            string destPath = GetUniqueDestinationPath(VaultDir, Path.GetFileName(sourcePath), isDirectory);
            MoveFileOrDirectory(sourcePath, destPath, isDirectory);

            PocketItem item = new PocketItem
            {
                DisplayName = isDirectory ? Path.GetFileName(sourcePath) : ClassifierService.GetFriendlyName(sourcePath),
                OriginalPath = sourcePath,
                StoredPath = destPath,
                ItemType = ClassifierService.GetItemType(destPath, isDirectory),
                IsManaged = true,
                Icon = IconExtractor.GetIcon(destPath)
            };

            targetGroup.Items.Add(item);
            return item;
        }

        public static bool RestoreItemToDesktop(PocketItem item)
        {
            SuppressAutoAbsorbUntilUtc = DateTime.UtcNow.AddSeconds(3);
            if (item == null || string.IsNullOrEmpty(item.StoredPath))
            {
                return false;
            }

            bool isDirectory = Directory.Exists(item.StoredPath);
            if (!isDirectory && !File.Exists(item.StoredPath))
            {
                return false;
            }

            ClearReadOnlyAttributes(item.StoredPath, isDirectory);

            string userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string targetDir = Path.GetDirectoryName(item.OriginalPath);
            if (string.IsNullOrEmpty(targetDir) || !Directory.Exists(targetDir))
            {
                targetDir = userDesktop;
            }

            string targetFileName = Path.GetFileName(item.OriginalPath);
            if (string.IsNullOrEmpty(targetFileName))
            {
                targetFileName = Path.GetFileName(item.StoredPath);
            }

            try
            {
                string destPath = GetUniqueDestinationPath(targetDir, targetFileName, isDirectory);
                MoveFileOrDirectory(item.StoredPath, destPath, isDirectory);
            }
            catch (UnauthorizedAccessException)
            {
                if (!string.Equals(targetDir, userDesktop, StringComparison.OrdinalIgnoreCase))
                {
                    string fallbackDest = GetUniqueDestinationPath(userDesktop, targetFileName, isDirectory);
                    MoveFileOrDirectory(item.StoredPath, fallbackDest, isDirectory);
                }
                else
                {
                    throw;
                }
            }

            IconExtractor.ClearCacheForPath(item.StoredPath);
            return true;
        }

        private const string AutoStartRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AutoStartValueName = "DesktopPocket";

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AutoStartRegPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    object val = key.GetValue(AutoStartValueName);
                    return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetAutoStart(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AutoStartRegPath, true))
            {
                if (key == null)
                {
                    return;
                }
                if (enabled)
                {
                    string exePath = Assembly.GetExecutingAssembly().Location;
                    key.SetValue(AutoStartValueName, string.Format("\"{0}\"", exePath));
                }
                else
                {
                    if (key.GetValue(AutoStartValueName) != null)
                    {
                        key.DeleteValue(AutoStartValueName, false);
                    }
                }
            }
        }

        public static bool IsRunningAsAdministrator()
        {
            try
            {
                WindowsIdentity identity = WindowsIdentity.GetCurrent();
                WindowsPrincipal principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        public static void CreateOrUpdateDesktopShortcut(string targetExePath)
        {
            if (string.IsNullOrEmpty(targetExePath) || !File.Exists(targetExePath))
            {
                targetExePath = Assembly.GetExecutingAssembly().Location;
            }

            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string lnkPath = Path.Combine(desktopDir, "DesktopPocket.lnk");
            CreateShortcutFile(lnkPath, targetExePath, "DesktopPocket - 桌面手机式图标收纳盒");

            string oldDesktopExe = Path.Combine(desktopDir, "DesktopPocket.exe");
            if (File.Exists(oldDesktopExe) && !string.Equals(oldDesktopExe, targetExePath, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(oldDesktopExe); } catch { }
            }
        }

        public static void CreateOrUpdateStartMenuShortcut(string targetExePath)
        {
            if (string.IsNullOrEmpty(targetExePath) || !File.Exists(targetExePath))
            {
                targetExePath = Assembly.GetExecutingAssembly().Location;
            }

            string programsDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            string lnkPath = Path.Combine(programsDir, "DesktopPocket.lnk");
            CreateShortcutFile(lnkPath, targetExePath, "DesktopPocket - 桌面手机式图标收纳盒");
        }

        private static void CreateShortcutFile(string shortcutPath, string targetExePath, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                throw new InvalidOperationException("无法创建快捷方式：WScript.Shell 不可用。");
            }

            object shell = Activator.CreateInstance(shellType);
            object shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                null,
                shell,
                new object[] { shortcutPath });

            Type scType = shortcut.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetExePath });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { Path.GetDirectoryName(targetExePath) });
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetExePath + ",0" });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }

        public static string GetEffectiveInstallDir()
        {
            try
            {
                if (File.Exists(InstallPrefsFilePath))
                {
                    string json = File.ReadAllText(InstallPrefsFilePath, Encoding.UTF8);
                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    InstallPreferences prefs = serializer.Deserialize<InstallPreferences>(json);
                    if (prefs != null && !string.IsNullOrWhiteSpace(prefs.InstallDir))
                    {
                        return prefs.InstallDir.Trim();
                    }
                }
            }
            catch
            {
            }

            string currentExe = Assembly.GetExecutingAssembly().Location;
            string currentDir = Path.GetDirectoryName(currentExe);
            if (!string.IsNullOrEmpty(currentDir) &&
                currentDir.IndexOf(@"\bin\Release", StringComparison.OrdinalIgnoreCase) < 0 &&
                currentDir.IndexOf(@"\bin\Debug", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return currentDir;
            }

            return InstallDir;
        }

        public static void SaveInstallDir(string targetDir)
        {
            if (string.IsNullOrWhiteSpace(targetDir))
            {
                return;
            }
            EnsureDirectories();
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            InstallPreferences prefs = new InstallPreferences { InstallDir = targetDir.Trim() };
            File.WriteAllText(InstallPrefsFilePath, serializer.Serialize(prefs), Encoding.UTF8);
        }

        public static void LaunchSelfUpdateFromPackage(string newPackageExePath, bool deletePackageAfterInstall)
        {
            LaunchSelfUpdateFromPackage(newPackageExePath, deletePackageAfterInstall, GetEffectiveInstallDir());
        }

        public static void LaunchSelfUpdateFromPackage(string newPackageExePath, bool deletePackageAfterInstall, string targetInstallDir)
        {
            if (string.IsNullOrEmpty(newPackageExePath) || !File.Exists(newPackageExePath))
            {
                throw new FileNotFoundException("找不到新版本安装包。", newPackageExePath);
            }

            if (string.IsNullOrWhiteSpace(targetInstallDir))
            {
                targetInstallDir = GetEffectiveInstallDir();
            }
            targetInstallDir = targetInstallDir.Trim();
            SaveInstallDir(targetInstallDir);

            string targetInstalledExe = Path.Combine(targetInstallDir, "DesktopPocket.exe");
            int currentPid = Process.GetCurrentProcess().Id;
            string tempScript = Path.Combine(Path.GetTempPath(), "DesktopPocket_SelfUpdate.ps1");
            string currentExe = Assembly.GetExecutingAssembly().Location;
            string currentDir = Path.GetDirectoryName(currentExe) ?? string.Empty;
            bool autoStart = IsAutoStartEnabled();

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");
            sb.AppendFormat("Wait-Process -Id {0} -Timeout 10\r\n", currentPid);
            sb.AppendLine("Start-Sleep -Milliseconds 400");
            sb.AppendFormat("$installDir = '{0}'\r\n", targetInstallDir.Replace("'", "''"));
            sb.AppendFormat("$installedExe = '{0}'\r\n", targetInstalledExe.Replace("'", "''"));
            sb.AppendFormat("$pkgExe = '{0}'\r\n", newPackageExePath.Replace("'", "''"));
            sb.AppendFormat("$oldExe = '{0}'\r\n", currentExe.Replace("'", "''"));
            sb.AppendFormat("$oldDir = '{0}'\r\n", currentDir.Replace("'", "''"));
            sb.AppendLine("if (-not (Test-Path $installDir)) { New-Item -ItemType Directory -Path $installDir -Force | Out-Null }");
            sb.AppendLine("Copy-Item -Path $pkgExe -Destination $installedExe -Force");
            if (deletePackageAfterInstall)
            {
                sb.AppendLine("if ($pkgExe -ne $installedExe -and (Test-Path $pkgExe)) { Remove-Item -Path $pkgExe -Force }");
            }
            sb.AppendLine("if ($oldExe -ne $installedExe -and (Test-Path $oldExe) -and ($oldExe -notlike '*\\bin\\Release\\*') -and ($oldExe -notlike '*\\bin\\Debug\\*')) {");
            sb.AppendLine("  Remove-Item -Path $oldExe -Force");
            sb.AppendLine("  if ((Test-Path $oldDir) -and (@(Get-ChildItem -Path $oldDir -Force).Count -eq 0)) { Remove-Item -Path $oldDir -Force }");
            sb.AppendLine("}");
            sb.AppendLine("$desktop = [Environment]::GetFolderPath('DesktopDirectory')");
            sb.AppendLine("$programs = [Environment]::GetFolderPath('Programs')");
            sb.AppendLine("$wsh = New-Object -ComObject WScript.Shell");
            sb.AppendLine("foreach ($lnk in @((Join-Path $desktop 'DesktopPocket.lnk'), (Join-Path $programs 'DesktopPocket.lnk'))) {");
            sb.AppendLine("  $sc = $wsh.CreateShortcut($lnk)");
            sb.AppendLine("  $sc.TargetPath = $installedExe");
            sb.AppendLine("  $sc.WorkingDirectory = $installDir");
            sb.AppendLine("  $sc.IconLocation = \"$installedExe,0\"");
            sb.AppendLine("  $sc.Save()");
            sb.AppendLine("}");
            sb.AppendLine("$oldDesktopExe = Join-Path $desktop 'DesktopPocket.exe'");
            sb.AppendLine("if (Test-Path $oldDesktopExe) { Remove-Item -Path $oldDesktopExe -Force }");
            if (autoStart)
            {
                sb.AppendLine("Set-ItemProperty -Path 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Run' -Name 'DesktopPocket' -Value \"`\"$installedExe`\"\"");
            }
            sb.AppendLine("Start-Process -FilePath $installedExe");
            sb.AppendFormat("Remove-Item -Path '{0}' -Force\r\n", tempScript.Replace("'", "''"));

            File.WriteAllText(tempScript, sb.ToString(), new UTF8Encoding(true));

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = string.Format("-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{0}\"", tempScript),
                UseShellExecute = false,
                CreateNoWindow = true
            };
            Process.Start(psi);
        }

        private static void ClearReadOnlyAttributes(string path, bool isDirectory)
        {
            try
            {
                if (isDirectory)
                {
                    DirectoryInfo dir = new DirectoryInfo(path);
                    if ((dir.Attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                    {
                        dir.Attributes &= ~FileAttributes.ReadOnly;
                    }
                    foreach (FileInfo file in dir.GetFiles("*", SearchOption.AllDirectories))
                    {
                        if ((file.Attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                        {
                            file.Attributes &= ~FileAttributes.ReadOnly;
                        }
                    }
                }
                else
                {
                    FileAttributes attrs = File.GetAttributes(path);
                    if ((attrs & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                    {
                        File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
                    }
                }
            }
            catch
            {
            }
        }

        public static int RestoreAllToDesktop(List<PocketGroup> groups)
        {
            SuppressAutoAbsorbUntilUtc = DateTime.UtcNow.AddSeconds(3);
            int count = 0;
            if (groups == null)
            {
                return count;
            }

            foreach (PocketGroup group in groups)
            {
                if (group.Items == null)
                {
                    continue;
                }
                foreach (PocketItem item in group.Items)
                {
                    try
                    {
                        if (RestoreItemToDesktop(item))
                        {
                            count++;
                        }
                    }
                    catch
                    {
                    }
                }
                group.Items.Clear();
            }

            groups.Clear();
            SaveGroups(groups);
            return count;
        }

        public static void LaunchItem(PocketItem item)
        {
            LaunchItemInternal(item, false);
        }

        public static void LaunchItemAsAdmin(PocketItem item)
        {
            LaunchItemInternal(item, true);
        }

        private static void LaunchItemInternal(PocketItem item, bool asAdmin)
        {
            if (item == null)
            {
                return;
            }

            string path = item.EffectivePath;
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            if (string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                ClassifierService.ShortcutInfo info = ClassifierService.ResolveShortcutInfo(path);
                if (!string.IsNullOrEmpty(info.TargetPath) &&
                    (File.Exists(info.TargetPath) || Directory.Exists(info.TargetPath)))
                {
                    ProcessStartInfo targetPsi = new ProcessStartInfo
                    {
                        FileName = info.TargetPath,
                        Arguments = info.Arguments ?? string.Empty,
                        UseShellExecute = true
                    };

                    if (!string.IsNullOrEmpty(info.WorkingDirectory) && Directory.Exists(info.WorkingDirectory))
                    {
                        targetPsi.WorkingDirectory = info.WorkingDirectory;
                    }
                    else
                    {
                        string parentDir = Path.GetDirectoryName(info.TargetPath);
                        if (!string.IsNullOrEmpty(parentDir) && Directory.Exists(parentDir))
                        {
                            targetPsi.WorkingDirectory = parentDir;
                        }
                    }

                    if (asAdmin)
                    {
                        targetPsi.Verb = "runas";
                    }

                    Process.Start(targetPsi);
                    return;
                }
            }

            ProcessStartInfo fallbackPsi = new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            };
            if (asAdmin)
            {
                fallbackPsi.Verb = "runas";
            }
            Process.Start(fallbackPsi);
        }

        public static string GetCopyablePath(PocketItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.EffectivePath))
            {
                return string.Empty;
            }

            string path = item.EffectivePath;
            if (string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string resolved = ClassifierService.ResolveShortcutTarget(path);
                if (!string.IsNullOrEmpty(resolved) && (File.Exists(resolved) || Directory.Exists(resolved)))
                {
                    return resolved;
                }
            }
            return path;
        }

        public static void OpenContainingFolder(PocketItem item)
        {
            string target = GetCopyablePath(item);
            if (string.IsNullOrEmpty(target))
            {
                return;
            }

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = string.Format("/select,\"{0}\"", target),
                UseShellExecute = true
            };
            Process.Start(psi);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct SHELLEXECUTEINFO
        {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpVerb;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpFile;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpParameters;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpDirectory;
            public int nShow;
            public IntPtr hInstApp;
            public IntPtr lpIDList;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpClass;
            public IntPtr hkeyClass;
            public uint dwHotKey;
            public IntPtr hIcon;
            public IntPtr hProcess;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO lpExecInfo);

        private const int SW_SHOW = 5;
        private const uint SEE_MASK_INVOKEIDLIST = 12;

        public static void ShowFileProperties(PocketItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.EffectivePath))
            {
                return;
            }

            SHELLEXECUTEINFO info = new SHELLEXECUTEINFO();
            info.cbSize = Marshal.SizeOf(info);
            info.lpVerb = "properties";
            info.lpFile = item.EffectivePath;
            info.nShow = SW_SHOW;
            info.fMask = SEE_MASK_INVOKEIDLIST;
            ShellExecuteEx(ref info);
        }

        private static string GetUniqueDestinationPath(string directory, string fileName, bool isDirectory)
        {
            string candidate = Path.Combine(directory, fileName);
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }

            string baseName = isDirectory ? fileName : Path.GetFileNameWithoutExtension(fileName);
            string ext = isDirectory ? string.Empty : Path.GetExtension(fileName);

            int index = 2;
            while (true)
            {
                string nextName = string.Format("{0} ({1}){2}", baseName, index, ext);
                string nextPath = Path.Combine(directory, nextName);
                if (!File.Exists(nextPath) && !Directory.Exists(nextPath))
                {
                    return nextPath;
                }
                index++;
            }
        }

        private static void MoveFileOrDirectory(string sourcePath, string destPath, bool isDirectory)
        {
            if (isDirectory)
            {
                try
                {
                    Directory.Move(sourcePath, destPath);
                }
                catch (IOException)
                {
                    CopyDirectoryRecursive(sourcePath, destPath);
                    Directory.Delete(sourcePath, true);
                }
            }
            else
            {
                try
                {
                    File.Move(sourcePath, destPath);
                }
                catch (IOException)
                {
                    File.Copy(sourcePath, destPath, false);
                    File.Delete(sourcePath);
                }
            }
        }

        private static void CopyDirectoryRecursive(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string destFile = Path.Combine(destDir, Path.GetFileName(file));
                File.Copy(file, destFile, false);
            }
            foreach (string subDir in Directory.GetDirectories(sourceDir))
            {
                string destSubDir = Path.Combine(destDir, Path.GetFileName(subDir));
                CopyDirectoryRecursive(subDir, destSubDir);
            }
        }
    }
}
