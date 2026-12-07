using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DesktopPocket.Models;

namespace DesktopPocket.Services
{
    public class ScanCandidate
    {
        public bool IsSelected { get; set; }
        public string DisplayName { get; set; }
        public string FullPath { get; set; }
        public string ItemType { get; set; }
        public string SuggestedCategory { get; set; }
        public System.Windows.Media.ImageSource Icon { get; set; }
    }

    public static class ClassifierService
    {
        public static readonly string[] DefaultCategories = new string[]
        {
            "开发工具",
            "办公软件",
            "常用网页",
            "常用软件",
            "影音娱乐",
            "文档资料",
            "图片素材",
            "压缩与安装包",
            "文件夹",
            "其他文件"
        };

        public static List<ScanCandidate> ScanDesktop()
        {
            List<ScanCandidate> list = new List<ScanCandidate>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string[] desktopDirs = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };

            foreach (string desktopPath in desktopDirs)
            {
                if (string.IsNullOrEmpty(desktopPath) || !Directory.Exists(desktopPath))
                {
                    continue;
                }

                try
                {
                    string[] files = Directory.GetFiles(desktopPath);
                    foreach (string file in files)
                    {
                        if (!seen.Add(file) || ShouldSkipPath(file, false))
                        {
                            continue;
                        }
                        list.Add(CreateCandidate(file, false));
                    }

                    string[] dirs = Directory.GetDirectories(desktopPath);
                    foreach (string dir in dirs)
                    {
                        if (!seen.Add(dir) || ShouldSkipPath(dir, true))
                        {
                            continue;
                        }
                        list.Add(CreateCandidate(dir, true));
                    }
                }
                catch
                {
                }
            }

            return list;
        }

        public static ScanCandidate CreateCandidate(string path, bool isDirectory)
        {
            string name = isDirectory
                ? Path.GetFileName(path)
                : GetFriendlyName(path);

            string itemType = GetItemType(path, isDirectory);
            string category = Classify(path, isDirectory);

            return new ScanCandidate
            {
                IsSelected = true,
                DisplayName = name,
                FullPath = path,
                ItemType = itemType,
                SuggestedCategory = category,
                Icon = IconExtractor.GetIcon(path)
            };
        }

        private static bool ShouldSkipPath(string path, bool isDirectory)
        {
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(name))
            {
                return true;
            }
            if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (name.StartsWith("DesktopPocket", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            try
            {
                FileAttributes attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.Hidden) == FileAttributes.Hidden ||
                    (attrs & FileAttributes.System) == FileAttributes.System)
                {
                    return true;
                }
            }
            catch
            {
                return true;
            }

            return false;
        }

        public static string GetFriendlyName(string filePath)
        {
            string ext = Path.GetExtension(filePath);
            if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFileNameWithoutExtension(filePath);
            }
            return Path.GetFileName(filePath);
        }

        public static string GetItemType(string path, bool isDirectory)
        {
            if (isDirectory)
            {
                return "文件夹";
            }

            string ext = (Path.GetExtension(path) ?? string.Empty).ToLowerInvariant();
            if (ext == ".lnk") return "快捷方式";
            if (ext == ".url") return "网页快捷方式";
            if (IsDocExtension(ext)) return "文档";
            if (IsImageExtension(ext)) return "图片";
            if (IsArchiveOrInstallerExtension(ext)) return "压缩/安装包";
            if (IsMediaExtension(ext)) return "音视频";
            return "文件";
        }

        public static string Classify(string path, bool isDirectory)
        {
            if (isDirectory)
            {
                return "文件夹";
            }

            string ext = (Path.GetExtension(path) ?? string.Empty).ToLowerInvariant();
            string nameLower = (Path.GetFileNameWithoutExtension(path) ?? string.Empty).ToLowerInvariant();

            if (ext == ".url")
            {
                return "常用网页";
            }

            if (ext == ".lnk")
            {
                string target = ResolveShortcutTarget(path).ToLowerInvariant();
                string combined = nameLower + " " + target;

                if (ContainsAny(combined, new string[] {
                    "code", "vscode", "visual studio", "git", "node", "python", "pycharm", "idea",
                    "intellij", "webstorm", "goland", "clion", "android studio", "docker", "postman",
                    "terminal", "powershell", "cmd", "xshell", "finalshell", "navicat", "dbeaver",
                    "cursor", "sublime", "notepad++", "antigravity"
                }))
                {
                    return "开发工具";
                }

                if (ContainsAny(combined, new string[] {
                    "word", "excel", "powerpoint", "wps", "office", "outlook", "onenote",
                    "feishu", "lark", "dingtalk", "钉钉", "飞书", "企业微信", "wechat", "微信",
                    "qq", "tim", "zoom", "teams", "tencent meeting", "腾讯会议", "notion", "obsidian"
                }))
                {
                    return "办公软件";
                }

                if (ContainsAny(combined, new string[] {
                    "steam", "epic", "wegame", "battlenet", "riot", "game", "music", "网易云",
                    "qq音乐", "spotify", "potplayer", "vlc", "bilibili", "哔哩哔哩", "iqiyi", "youku"
                }))
                {
                    return "影音娱乐";
                }

                return "常用软件";
            }

            if (IsDocExtension(ext)) return "文档资料";
            if (IsImageExtension(ext)) return "图片素材";
            if (IsArchiveOrInstallerExtension(ext)) return "压缩与安装包";
            if (IsMediaExtension(ext)) return "影音娱乐";

            return "其他文件";
        }

        private static bool ContainsAny(string text, string[] keywords)
        {
            foreach (string kw in keywords)
            {
                if (text.Contains(kw))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsDocExtension(string ext)
        {
            return ext == ".doc" || ext == ".docx" || ext == ".pdf" || ext == ".txt" ||
                   ext == ".md" || ext == ".xls" || ext == ".xlsx" || ext == ".ppt" ||
                   ext == ".pptx" || ext == ".csv" || ext == ".rtf";
        }

        private static bool IsImageExtension(string ext)
        {
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".gif" ||
                   ext == ".bmp" || ext == ".webp" || ext == ".svg" || ext == ".ico";
        }

        private static bool IsArchiveOrInstallerExtension(string ext)
        {
            return ext == ".zip" || ext == ".rar" || ext == ".7z" || ext == ".tar" ||
                   ext == ".gz" || ext == ".exe" || ext == ".msi" || ext == ".iso";
        }

        private static bool IsMediaExtension(string ext)
        {
            return ext == ".mp3" || ext == ".wav" || ext == ".flac" || ext == ".mp4" ||
                   ext == ".mkv" || ext == ".avi" || ext == ".mov";
        }

        public class ShortcutInfo
        {
            public string TargetPath { get; set; }
            public string Arguments { get; set; }
            public string WorkingDirectory { get; set; }
        }

        public static ShortcutInfo ResolveShortcutInfo(string lnkPath)
        {
            ShortcutInfo info = new ShortcutInfo();
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    return info;
                }

                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { lnkPath });

                if (shortcut == null)
                {
                    return info;
                }

                Type scType = shortcut.GetType();
                object target = scType.InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null);
                object args = scType.InvokeMember("Arguments", BindingFlags.GetProperty, null, shortcut, null);
                object workDir = scType.InvokeMember("WorkingDirectory", BindingFlags.GetProperty, null, shortcut, null);

                info.TargetPath = target != null ? target.ToString() : string.Empty;
                info.Arguments = args != null ? args.ToString() : string.Empty;
                info.WorkingDirectory = workDir != null ? workDir.ToString() : string.Empty;
                return info;
            }
            catch
            {
                return info;
            }
        }

        public static string ResolveShortcutTarget(string lnkPath)
        {
            ShortcutInfo info = ResolveShortcutInfo(lnkPath);
            return info.TargetPath ?? string.Empty;
        }
    }
}
