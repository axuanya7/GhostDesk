using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace GhostDesk
{
    internal static class IconHelper
    {
        private const int MaxCacheEntries = 256;
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, CacheEntry> Cache =
            new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly LinkedList<string> CacheOrder =
            new LinkedList<string>();
        private static BitmapSource _fallbackAppIcon;

        private sealed class CacheEntry
        {
            public BitmapSource Image;
            public LinkedListNode<string> Node;
        }

        internal static int CacheCount
        {
            get
            {
                lock (CacheLock)
                {
                    return Cache.Count;
                }
            }
        }

        internal static void ClearCache()
        {
            lock (CacheLock)
            {
                Cache.Clear();
                CacheOrder.Clear();
            }
        }

        internal static void TrimCache(ICollection<string> activeKeys)
        {
            if (activeKeys == null)
            {
                return;
            }

            lock (CacheLock)
            {
                List<string> toRemove = new List<string>();
                foreach (string key in Cache.Keys)
                {
                    if (!activeKeys.Contains(key))
                    {
                        toRemove.Add(key);
                    }
                }

                for (int i = 0; i < toRemove.Count; i++)
                {
                    CacheEntry entry;
                    if (Cache.TryGetValue(toRemove[i], out entry))
                    {
                        if (entry.Node != null)
                        {
                            CacheOrder.Remove(entry.Node);
                        }
                        Cache.Remove(toRemove[i]);
                    }
                }
            }
        }

        public static BitmapSource GetIcon(DesktopItem item)
        {
            if (item == null)
            {
                return GetFallbackApplicationIcon();
            }

            string key = (item.Type ?? "") + "|" + (item.Path ?? "") + "|" + (item.IconPath ?? "");
            lock (CacheLock)
            {
                CacheEntry cached;
                if (Cache.TryGetValue(key, out cached) && cached != null)
                {
                    if (cached.Node != null && !ReferenceEquals(cached.Node, CacheOrder.First))
                    {
                        CacheOrder.Remove(cached.Node);
                        CacheOrder.AddFirst(cached.Node);
                    }
                    return cached.Image;
                }
            }

            BitmapSource result = ExtractIcon(item);
            if (result != null && result.CanFreeze)
            {
                result.Freeze();
            }

            if (result != null)
            {
                lock (CacheLock)
                {
                    CacheEntry existing;
                    if (Cache.TryGetValue(key, out existing) && existing != null)
                    {
                        existing.Image = result;
                        if (existing.Node != null && !ReferenceEquals(existing.Node, CacheOrder.First))
                        {
                            CacheOrder.Remove(existing.Node);
                            CacheOrder.AddFirst(existing.Node);
                        }
                    }
                    else
                    {
                        LinkedListNode<string> node = CacheOrder.AddFirst(key);
                        Cache[key] = new CacheEntry { Image = result, Node = node };
                        while (Cache.Count > MaxCacheEntries && CacheOrder.Last != null)
                        {
                            string oldestKey = CacheOrder.Last.Value;
                            CacheOrder.RemoveLast();
                            Cache.Remove(oldestKey);
                        }
                    }
                }
            }
            return result;
        }

        private static BitmapSource GetFallbackApplicationIcon()
        {
            if (_fallbackAppIcon != null)
            {
                return _fallbackAppIcon;
            }

            BitmapSource icon = FromIconHandle(SystemIcons.Application.Handle);
            if (icon == null)
            {
                using (Bitmap bitmap = SystemIcons.Application.ToBitmap())
                {
                    icon = FromBitmap(bitmap);
                }
            }

            if (icon != null && icon.CanFreeze)
            {
                icon.Freeze();
            }

            _fallbackAppIcon = icon;
            return _fallbackAppIcon;
        }

        private static BitmapSource ExtractIcon(DesktopItem item)
        {
            string path = item.Path;
            if (!string.IsNullOrEmpty(item.IconPath))
            {
                BitmapSource customIcon = LoadCustomIcon(item.IconPath);
                if (customIcon != null)
                {
                    return customIcon;
                }
            }

            if (string.IsNullOrEmpty(path) || path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                BitmapSource shellIcon = ExtractByShellItem(ShellUriToParsingName(path), 48, 0);
                if (shellIcon != null)
                {
                    return shellIcon;
                }

                return GetFallbackApplicationIcon();
            }

            try
            {
                BitmapSource imageThumbnail = LoadImageThumbnail(path);
                if (imageThumbnail != null)
                {
                    return imageThumbnail;
                }

                string extension = Path.GetExtension(path).ToLowerInvariant();
                bool isImageFile = extension == ".jpg" || extension == ".jpeg" ||
                    extension == ".png" || extension == ".bmp" || extension == ".gif" ||
                    extension == ".tif" || extension == ".tiff";
                int shellOptions = isImageFile ? 0 : NativeMethods.SIIGBF_ICONONLY;
                BitmapSource shellItemIcon = ExtractByShellItem(path, 48, shellOptions);
                if (shellItemIcon != null)
                {
                    return shellItemIcon;
                }

                // ① 快捷方式：Shell 解析隐藏的 .lnk 常失败，改用它指向的目标取图标
                if (extension == ".lnk")
                {
                    string target = ReadShortcutTarget(path);
                    if (!string.IsNullOrEmpty(target))
                    {
                        BitmapSource targetIcon = ExtractByShellItem(
                            target, 48, NativeMethods.SIIGBF_ICONONLY);
                        if (targetIcon != null)
                        {
                            return targetIcon;
                        }
                    }
                }

                // ② 带 HIDDEN/SYSTEM 属性的文件 Shell 会拒绝出图标：临时摘掉再取一次
                BitmapSource unhiddenIcon = ExtractByTemporarilyUnhiding(path, shellOptions);
                if (unhiddenIcon != null)
                {
                    return unhiddenIcon;
                }

                // ③ 最后按扩展名关联图标兜底（不访问文件本身）
                BitmapSource associatedIcon = ExtractByExtension(path);
                if (associatedIcon != null)
                {
                    return associatedIcon;
                }

                NativeMethods.SHFILEINFO info = new NativeMethods.SHFILEINFO();
                uint flags = NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON;
                if (!File.Exists(path) && !Directory.Exists(path))
                {
                    flags |= NativeMethods.SHGFI_USEFILEATTRIBUTES;
                }

                IntPtr result = NativeMethods.SHGetFileInfo(
                    path,
                    0,
                    ref info,
                    (uint)Marshal.SizeOf(typeof(NativeMethods.SHFILEINFO)),
                    flags);

                if (result != IntPtr.Zero && info.hIcon != IntPtr.Zero)
                {
                    try
                    {
                        return FromIconHandle(info.hIcon);
                    }
                    finally
                    {
                        NativeMethods.DestroyIcon(info.hIcon);
                    }
                }
            }
            catch (Exception ex)
            {
                Diag("  extract EX " + path + " :: " + ex.GetType().Name + " " + ex.Message);
            }

            Diag("  FALLBACK Application icon for: " + (path ?? "<null>") + " | type=" + (item.Type ?? "") + " | iconPath=" + (item.IconPath ?? ""));

            return GetFallbackApplicationIcon();
        }

        private static string ReadShortcutTarget(string shortcutPath)
        {
            try
            {
                if (!File.Exists(shortcutPath))
                {
                    return null;
                }

                object target = DesktopItemControl.ReadWindowsShortcutProperty(
                    shortcutPath, "TargetPath");
                string text = target as string;
                if (string.IsNullOrWhiteSpace(text))
                {
                    return null;
                }

                text = Environment.ExpandEnvironmentVariables(text.Trim().Trim('"'));
                if (File.Exists(text) || Directory.Exists(text))
                {
                    return text;
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        private static BitmapSource ExtractByTemporarilyUnhiding(string path, int options)
        {
            FileAttributes original;
            bool restore = false;

            try
            {
                original = File.GetAttributes(path);
                if ((original & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                {
                    return null;
                }

                File.SetAttributes(
                    path,
                    original & ~(FileAttributes.Hidden | FileAttributes.System));
                restore = true;
            }
            catch
            {
                return null;
            }

            try
            {
                return ExtractByShellItem(path, 48, options);
            }
            finally
            {
                if (restore)
                {
                    try
                    {
                        File.SetAttributes(path, original);
                    }
                    catch
                    {
                    }
                }
            }
        }

        private static BitmapSource ExtractByExtension(string path)
        {
            try
            {
                NativeMethods.SHFILEINFO info = new NativeMethods.SHFILEINFO();
                uint flags = NativeMethods.SHGFI_ICON |
                    NativeMethods.SHGFI_LARGEICON |
                    NativeMethods.SHGFI_USEFILEATTRIBUTES;
                const uint FileAttributeNormal = 0x80;

                IntPtr result = NativeMethods.SHGetFileInfo(
                    path,
                    FileAttributeNormal,
                    ref info,
                    (uint)Marshal.SizeOf(typeof(NativeMethods.SHFILEINFO)),
                    flags);

                if (result != IntPtr.Zero && info.hIcon != IntPtr.Zero)
                {
                    try
                    {
                        return FromIconHandle(info.hIcon);
                    }
                    finally
                    {
                        NativeMethods.DestroyIcon(info.hIcon);
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private static BitmapSource LoadCustomIcon(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }

            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension == ".exe" || extension == ".dll")
            {
                return ExtractByShellItem(path, 48, NativeMethods.SIIGBF_ICONONLY);
            }

            return LoadBitmapWithMaxDimension(path, 96);
        }

        private static BitmapSource LoadImageThumbnail(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension != ".jpg" && extension != ".jpeg" && extension != ".png" &&
                extension != ".bmp" && extension != ".gif" && extension != ".tif" && extension != ".tiff")
            {
                return null;
            }

            return LoadBitmapWithMaxDimension(path, 96);
        }

        internal static BitmapSource LoadBitmapWithMaxDimension(string path, int maxDimension)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path) || maxDimension <= 0)
            {
                return null;
            }

            try
            {
                string extension = Path.GetExtension(path).ToLowerInvariant();
                int pixelWidth = 0;
                int pixelHeight = 0;

                if (extension != ".ico")
                {
                    using (FileStream probeStream = new FileStream(
                        path,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete))
                    {
                        BitmapDecoder decoder = BitmapDecoder.Create(
                            probeStream,
                            BitmapCreateOptions.DelayCreation,
                            BitmapCacheOption.None);
                        if (decoder.Frames.Count > 0)
                        {
                            pixelWidth = decoder.Frames[0].PixelWidth;
                            pixelHeight = decoder.Frames[0].PixelHeight;
                        }
                    }
                }

                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                if (extension == ".ico")
                {
                    image.DecodePixelWidth = maxDimension;
                }
                else if (pixelHeight > pixelWidth && pixelHeight > maxDimension)
                {
                    image.DecodePixelHeight = maxDimension;
                }
                else if (pixelWidth > maxDimension || (pixelWidth == 0 && pixelHeight == 0))
                {
                    image.DecodePixelWidth = maxDimension;
                }

                image.UriSource = new Uri(path, UriKind.Absolute);
                image.EndInit();
                if (image.CanFreeze)
                {
                    image.Freeze();
                }

                return image;
            }
            catch
            {
                return null;
            }
        }

        private static BitmapSource ExtractByShellItem(string path, int size, int options)
        {
            if (string.IsNullOrEmpty(path))
            {
                Diag("  shell-item: empty path");
                return null;
            }

            NativeMethods.IShellItemImageFactory factory = null;
            try
            {
                Guid factoryGuid = new Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B");
                NativeMethods.SHCreateItemFromParsingName(path, IntPtr.Zero, ref factoryGuid, out factory);
                if (factory == null)
                {
                    return null;
                }

                IntPtr hBitmap;
                factory.GetImage(
                    new NativeMethods.SIZE(size, size),
                    NativeMethods.SIIGBF_BIGGERSIZEOK | options,
                    out hBitmap);

                try
                {
                    if (hBitmap == IntPtr.Zero)
                    {
                        Diag("  shell-item: null bitmap " + path);
                        return null;
                    }

                    BitmapSource result = Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap,
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    if (result.CanFreeze)
                    {
                        result.Freeze();
                    }

                    return result;
                }
                finally
                {
                    if (hBitmap != IntPtr.Zero)
                    {
                        NativeMethods.DeleteObject(hBitmap);
                    }
                }
            }
            catch (Exception ex)
            {
                Diag("  shell-item EX " + path + " :: " + ex.GetType().Name + " " + ex.Message);
                return null;
            }
            finally
            {
                if (factory != null && Marshal.IsComObject(factory))
                {
                    Marshal.ReleaseComObject(factory);
                }
            }
        }

        private static readonly object DiagLock = new object();
        private const long MaxDiagLogBytes = 512 * 1024;

        /// <summary>
        /// 图标提取诊断日志：默认关闭，仅当环境变量 GHOSTDESK_DEBUG_ICON=1 时写入，
        /// 且单文件超过 512 KB 时自动轮转为 .old，防止日志无限膨胀。
        /// </summary>
        private static void Diag(string message)
        {
            if (!string.Equals(
                    Environment.GetEnvironmentVariable("GHOSTDESK_DEBUG_ICON"),
                    "1",
                    StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                string path = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "icon-diag.log");
                string line = DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + "\r\n";
                System.Text.Encoding utf8 = new System.Text.UTF8Encoding(false);
                lock (DiagLock)
                {
                    if (File.Exists(path))
                    {
                        FileInfo info = new FileInfo(path);
                        if (info.Length > MaxDiagLogBytes)
                        {
                            File.Copy(path, path + ".old", true);
                            File.WriteAllText(path, line, utf8);
                            return;
                        }
                    }

                    File.AppendAllText(path, line, utf8);
                }
            }
            catch
            {
            }
        }

        private static string ShellUriToParsingName(string path)
        {
            if (string.Equals(path, "shell:MyComputerFolder", StringComparison.OrdinalIgnoreCase))
            {
                return "shell:::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
            }
            if (string.Equals(path, "shell:ControlPanelFolder", StringComparison.OrdinalIgnoreCase))
            {
                return "shell:::{21EC2020-3AEA-1069-A2DD-08002B30309D}";
            }
            if (string.Equals(path, "shell:RecycleBinFolder", StringComparison.OrdinalIgnoreCase))
            {
                return "shell:::{645FF040-5081-101B-9F08-00AA002F954E}";
            }

            return null;
        }

        private static BitmapSource FromIconHandle(IntPtr hIcon)
        {
            if (hIcon == IntPtr.Zero)
            {
                return null;
            }

            BitmapSource result = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            if (result.CanFreeze)
            {
                result.Freeze();
            }

            return result;
        }

        private static BitmapSource FromBitmap(Bitmap bitmap)
        {
            IntPtr hBitmap = bitmap.GetHbitmap();
            try
            {
                BitmapSource result = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromWidthAndHeight(48, 48));
                if (result.CanFreeze)
                {
                    result.Freeze();
                }
                return result;
            }
            finally
            {
                NativeMethods.DeleteObject(hBitmap);
            }
        }
    }
}
