using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Markup;
using System.Windows.Threading;

namespace GhostDesk
{
    internal class RegionControl : Border
    {
        private const double HiddenOpacity = 0.0;
        internal const string ItemDragFormat = "GhostDesk-ItemDrag";

        private readonly RegionConfig _model;
        private readonly Action<RegionControl> _removeCallback;
        private readonly Func<bool> _changeCallback;
        private readonly Action<DesktopItem> _openCallback;
        private readonly Canvas _dragLayer;
        private readonly Func<List<RegionConfig>> _launchTargetsProvider;
        private readonly Action<DesktopItem, string> _addToLaunchCallback;
        private readonly Func<DesktopItem, bool> _synchronizeVisibilityCallback;
        private readonly StorageManifest _manifest;

        private RegionItemsPanel _itemsHost;
        private ScrollViewer _itemsScroll;
        private Grid _shellGrid;
        private Border _surfaceBorder;
        private Grid _rootGrid;
        private Thickness _contentPadding = new Thickness(7);
        private static readonly BitmapCache FadeBitmapCache = CreateFrozenBitmapCache();
        private static readonly BlurEffect GroupBackdropBlur = CreateFrozenGroupBlur();
        private static readonly DropShadowEffect InternalDragGhostShadow = CreateFrozenDragGhostShadow();

        private static BitmapCache CreateFrozenBitmapCache()
        {
            BitmapCache cache = new BitmapCache { EnableClearType = true };
            cache.Freeze();
            return cache;
        }

        private static BlurEffect CreateFrozenGroupBlur()
        {
            BlurEffect blur = new BlurEffect { Radius = 10.0 };
            blur.Freeze();
            return blur;
        }

        private static DropShadowEffect CreateFrozenDragGhostShadow()
        {
            DropShadowEffect shadow = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 14,
                ShadowDepth = 5,
                Opacity = 0.28
            };
            shadow.Freeze();
            return shadow;
        }
        private RowDefinition _firstRow;
        private RowDefinition _secondRow;
        private ColumnDefinition _firstColumn;
        private ColumnDefinition _secondColumn;
        private RowDefinition _headerRow;
        private RowDefinition _contentRow;
        private ColumnDefinition _headerColumn;
        private ColumnDefinition _contentColumn;
        private TextBlock _titleText;
        private Border _header;
        private Grid _headerGrid;
        private Border _headerDragArea;
        private TextBlock _collapseGlyph;
        private Button _collapseButton;
        private Button _launchButton;
        [Flags]
        internal enum ResizeEdgeFlags
        {
            None = 0,
            Left = 1,
            Right = 2,
            Top = 4,
            Bottom = 8
        }

        private readonly List<Thumb> _resizeThumbs = new List<Thumb>(8);
        private bool _resizing;
        private ResizeEdgeFlags _activeResizeEdges;
        private Rect _resizeStartRect;
        private Point _resizeStartCursorInCanvas;
        private static readonly ControlTemplate InvisibleThumbTemplate = CreateInvisibleThumbTemplate();

        private bool IsResizing
        {
            get
            {
                if (_resizing)
                {
                    return true;
                }

                for (int i = 0; i < _resizeThumbs.Count; i++)
                {
                    if (_resizeThumbs[i] != null && _resizeThumbs[i].IsDragging)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        private static ControlTemplate CreateInvisibleThumbTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(Thumb));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            template.VisualTree = border;
            template.Seal();
            return template;
        }
        private bool _moving;
        private bool _interactionActive;
        private int _modalDialogDepth;
        private bool _hoverActive;
        private Point _moveStart;
        private Point _regionStart;
        private Action<RegionControl> _moveStartedCallback;
        private Action<RegionControl, double, double> _moveCallback;
        private Action<RegionControl> _moveEndedCallback;
        private bool _hidden;
        private bool _opacityAnimationRunning;
        private int _opacityAnimationGeneration;
        private bool _collapsed;
        private double _expandedWidth;
        private double _expandedHeight;
        private bool _autoExpanded;
        /// <summary>最近一次自动展开的时间：展开瞬间 WPF 会误报 MouseLeave，用它挡掉。</summary>
        private DateTime _lastAutoExpandUtc = DateTime.MinValue;

        /// <summary>自动展开后轮询真实光标位置，只有真的离开分区才收起。</summary>
        private DispatcherTimer _collapseWatch;

        /// <summary>连续几次检测到光标在分区外（约 150ms 一次）。</summary>
        private int _outsideTicks;
        private bool _pinnedExpanded;
        private Action<RegionControl> _layoutChangedCallback;

        /// <summary>贴边朝向变化后的回调，由桌面窗口负责重新布局。</summary>
        private Action<RegionControl> _dockAnchorChangedCallback;
        /// <summary>缩放时的尺寸吸附（返回吸附后的尺寸），由桌面层提供。</summary>
        private Func<RegionControl, double, double, Size> _sizeSnapProvider;

        /// <summary>工作区（屏幕可用区域），来自桌面层；尺寸变化后靠它继续贴边。</summary>
        private Func<Rect> _workspaceProvider;

        /// <summary>缩放结束回调，用于清理参考线。</summary>
        private Action<RegionControl> _resizeEndedCallback;

        /// <summary>打开「外观材质」编辑窗口的回调。</summary>
        private Action<RegionConfig> _materialEditor;

        /// <summary>子项文件重命名后同步到一键启动列表的回调。</summary>
        private Action<string, string, string> _itemRenamedCallback;

        /// <summary>是否放出「外观材质」入口（材质功能验收后再置为 true）。</summary>
        private static readonly bool MaterialUiEnabled = true;

        private string _collapseHoverTrigger;
        private TextBox _renameBox;
        private DesktopItemControl _internalDragItem;
        private Border _internalDragGhost;
        private TranslateTransform _internalDragGhostMotion;
        private Point _internalDragGrabOffset;
        private bool _internalDragActive;
        private bool _oleFallbackPending;
        private bool _internalDragMouseCaptured;
        private bool _oleTransferQueued;
        private bool _oleTransferRunning;
        private bool _resumeCaptureFromOle;
        private int _internalDragSession;
        private long _lastOlePointerSampleTicks;
        private Point? _pendingReorder;
        private bool _reorderFrameQueued;
        private TimeSpan? _lastReorderRenderingTime;
        private List<DesktopItemControl> _dragPreviewOrder;
        private List<DesktopItemControl> _dragAutoFlowControls;
        private List<Rect> _dragAutoFlowSlotRects;
        private List<Rect> _dragSlotRects;
        private DesktopItemControl _mergeTargetControl;
        private DispatcherTimer _pinHoldTimer;
        private Point _pinHoldAnchorScreen;
        private Point _pinDropHostCellPos;
        private bool _pinDropArmed;
        private bool _pinDropByHold;
        private Border _pinTargetVisual;
        private TextBlock _pinTargetBadgeText;
        private GroupFolderWindow _openGroupWindow;
        private DispatcherTimer _groupHoverOpenTimer;
        private DesktopItemControl _pendingHoverGroupControl;
        private int _groupHoverOpenDelayMs = AppConfig.DefaultGroupHoverOpenDelayMs;
        private bool _suppressRefreshOnGroupClose;
        private const double InternalDragExitMargin = 12.0;
        private const double ReorderHysteresis = 8.0;
        private const double ReorderSlideDurationMs = 175.0;
        private const double DropSettleDurationMs = 150.0;
        private const double PlaceholderGlideDurationMs = 95.0;
        private const double MergeTargetInset = 17.0;
        private int _customPinHoldDelayMs = AppConfig.DefaultCustomPinHoldDelayMs;
        private const double CustomPinHoldMoveTolerance = 7.0;
        private const double CustomPinArmedBreakDistance = 18.0;

        internal enum DragSlotActionKind
        {
            Reorder,
            Merge
        }

        internal struct DragSlotDecision
        {
            public DragSlotActionKind Action;
            public int TargetSlot;
        }
        private readonly Dictionary<DesktopItemControl, Point> _itemTargetOffsets =
            new Dictionary<DesktopItemControl, Point>();
        private readonly Dictionary<DesktopItemControl, IconOffsetMotion> _itemOffsetMotions =
            new Dictionary<DesktopItemControl, IconOffsetMotion>();

        private sealed class IconOffsetMotion
        {
            public readonly TranslateTransform Transform;
            public Point Start;
            public Point Target;
            public long Started;
            public double DurationMs;
            public bool Active;

            public IconOffsetMotion(TranslateTransform transform)
            {
                Transform = transform;
                DurationMs = ReorderSlideDurationMs;
            }
        }

        public event Action<RegionControl, bool> HoverChanged;
        public event Action<RegionControl, bool> InteractionChanged;

        internal class ItemDragPayload
        {
            public DesktopItem Item;
            public RegionControl Source;
            public DesktopItemControl Control;
            public bool Dropped;
        }

        public RegionConfig Model
        {
            get { return _model; }
        }

        public void SetMoveCallbacks(
            Action<RegionControl> started,
            Action<RegionControl, double, double> moved,
            Action<RegionControl> ended)
        {
            _moveStartedCallback = started;
            _moveCallback = moved;
            _moveEndedCallback = ended;
        }

        public void SetLayoutChangedCallback(Action<RegionControl> callback)
        {
            _layoutChangedCallback = callback;
        }

        public void SetDockAnchorChangedCallback(Action<RegionControl> callback)
        {
            _dockAnchorChangedCallback = callback;
        }

        /// <summary>由桌面层注入工作区尺寸，供收起 / 展开后继续贴边使用。</summary>
        public void SetWorkspaceProvider(Func<Rect> provider)
        {
            _workspaceProvider = provider;
        }

        /// <summary>启动还原后调用：收起状态的分区也按真实尺寸重新贴回它原来贴着的那条边。</summary>
        public void RealignAfterRestore()
        {
            KeepDockedEdgeAfterResize(_expandedWidth, _expandedHeight, false);
        }

        public void SetMaterialEditor(Action<RegionConfig> editor)
        {
            _materialEditor = editor;
        }

        public void SetItemRenamedCallback(Action<string, string, string> callback)
        {
            _itemRenamedCallback = callback;
        }

        internal void NotifyItemPathRenamed(string oldPath, string newPath, string newName)
        {
            if (_itemRenamedCallback != null)
            {
                _itemRenamedCallback(oldPath, newPath, newName);
            }
        }
        public void SetResizeSnapping(
            Func<RegionControl, double, double, Size> snapProvider,
            Action<RegionControl> endedCallback)
        {
            _sizeSnapProvider = snapProvider;
            _resizeEndedCallback = endedCallback;
        }

        public void RefreshDockLayout()
        {
            if (_header == null)
            {
                return;
            }

            double previousWidth = double.IsNaN(Width) || Width <= 0 ? _expandedWidth : Width;
            double previousHeight = double.IsNaN(Height) || Height <= 0 ? _expandedHeight : Height;

            UpdateDockChrome();
            if (_collapsed)
            {
                ApplyCollapsedDimensions();
            }
            else
            {
                Width = _expandedWidth;
                Height = _expandedHeight;
            }

            KeepDockedEdgeAfterResize(previousWidth, previousHeight, true);
            NotifyLayoutChanged();
        }

        public void ApplyPosition(double x, double y)
        {
            Canvas.SetLeft(this, x);
            Canvas.SetTop(this, y);
            _model.X = x;
            _model.Y = y;
        }

        public bool IsHidden
        {
            get { return _hidden; }
        }

        public bool IsOpacityAnimating
        {
            get { return _opacityAnimationRunning; }
        }

        public bool NeedsFastTimer
        {
            get
            {
                return _opacityAnimationRunning;
            }
        }

        public bool IsCollapsed
        {
            get { return _collapsed; }
        }

        public bool HasOpenContextMenu
        {
            get
            {
                ContextMenu menu = ContextMenu;
                if (menu != null && menu.IsOpen)
                {
                    return true;
                }

                foreach (UIElement child in _itemsHost.Children)
                {
                    DesktopItemControl item = child as DesktopItemControl;
                    if (item != null && item.ContextMenu != null && item.ContextMenu.IsOpen)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public bool IsRenaming
        {
            get { return _renameBox != null; }
        }

        public bool IsInternalDragActive
        {
            get { return _internalDragActive; }
        }

        public RegionControl(
            RegionConfig model,
            Action<RegionControl> removeCallback,
            Func<bool> changeCallback,
            Action<DesktopItem> openCallback,
            Canvas dragLayer,
            string collapseHoverTrigger,
            Func<List<RegionConfig>> launchTargetsProvider,
            Action<DesktopItem, string> addToLaunchCallback,
            Func<DesktopItem, bool> synchronizeVisibilityCallback,
            StorageManifest manifest)
        {
            _model = model;
            _removeCallback = removeCallback;
            _changeCallback = changeCallback;
            _openCallback = openCallback;
            _dragLayer = dragLayer;
            _launchTargetsProvider = launchTargetsProvider;
            _addToLaunchCallback = addToLaunchCallback;
            _synchronizeVisibilityCallback = synchronizeVisibilityCallback;
            _manifest = manifest;
            SetCollapseHoverTrigger(collapseHoverTrigger);

            Width = model.Width;
            Height = model.Height;
            _expandedWidth = model.Width;
            _expandedHeight = model.Height;
            Canvas.SetLeft(this, model.X);
            Canvas.SetTop(this, model.Y);

            AllowDrop = true;
            ClipToBounds = false;
            SnapsToDevicePixels = true;
            Focusable = false;
            FocusVisualStyle = null;
            Opacity = 1.0;
            BorderThickness = new Thickness(0);
            CornerRadius = new CornerRadius(16);
            Padding = new Thickness(0);
            Background = Brushes.Transparent;
            BorderBrush = null;
            Effect = null;

            BuildUi();
            ApplyMaterial(null);

            // 启动时按保存的收纳状态还原
            _collapsed = model.Collapsed;
            UpdateDockChrome();
            if (_collapsed)
            {
                ApplyCollapsedDimensions();
            }
        }

        public void SetCollapseHoverTrigger(string value)
        {
            if (!string.Equals(
                    value,
                    AppConfig.CollapseHoverRow,
                    StringComparison.OrdinalIgnoreCase))
            {
                _collapseHoverTrigger = AppConfig.CollapseHoverButton;
            }
            else
            {
                _collapseHoverTrigger = AppConfig.CollapseHoverRow;
            }
        }

        public void SetGroupHoverOpenDelayMs(int delayMs)
        {
            if (delayMs < 0)
            {
                delayMs = 0;
            }
            else if (delayMs > 1500)
            {
                delayMs = 1500;
            }

            _groupHoverOpenDelayMs = delayMs;
            if (_groupHoverOpenTimer != null)
            {
                _groupHoverOpenTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(15, _groupHoverOpenDelayMs));
            }
        }

        public void SetCustomPinHoldDelayMs(int delayMs)
        {
            if (delayMs < 100)
            {
                delayMs = 100;
            }
            else if (delayMs > 2000)
            {
                delayMs = 2000;
            }

            _customPinHoldDelayMs = delayMs;
            if (_pinHoldTimer != null)
            {
                _pinHoldTimer.Interval = TimeSpan.FromMilliseconds(_customPinHoldDelayMs);
            }
        }

        public void RefreshItems()
        {
            _itemsHost.Children.Clear();
            bool showExtensions = ShouldShowExtensions();
            foreach (DesktopItem item in _model.Items)
            {
                DesktopItemControl control = new DesktopItemControl(
                    item,
                    HandleItemOpen,
                    RemoveItem,
                    ShowItemLocation,
                    ItemChanged,
                    RestoreItemToDesktop,
                    _addToLaunchCallback,
                    _launchTargetsProvider,
                    showExtensions);
                control.InteractionStarted += delegate { SetInteraction(true); };
                control.InteractionEnded += delegate { SetInteraction(false); };
                if (item != null && item.IsGroup)
                {
                    control.GroupHoverEntered += GroupTile_HoverEntered;
                    control.GroupHoverLeft += GroupTile_HoverLeft;
                }
                _itemsHost.Children.Add(control);
            }
        }

        private void ItemChanged()
        {
            RefreshItems();
            NotifyChanged();
        }

        private bool RestoreItemToDesktop(DesktopItem item)
        {
            int index = item == null ? -1 : _model.Items.IndexOf(item);
            if (index < 0)
            {
                return false;
            }

            string storedPath = ItemStorage.NormalizePath(item.Path);
            bool legacyManaged = !string.IsNullOrEmpty(storedPath) &&
                ItemStorage.IsManagedPath(storedPath) &&
                (File.Exists(storedPath) || Directory.Exists(storedPath));

            if (legacyManaged)
            {
                return RestoreLegacyStoredItem(item, index, storedPath);
            }

            // 新语义：文件一直在桌面原地，放回桌面 = 移除引用 + 恢复可见性
            _model.Items.RemoveAt(index);
            RefreshItems();

            if (!SynchronizeVisibility(item))
            {
                _model.Items.Insert(
                    Math.Min(index, _model.Items.Count),
                    item);
                RefreshItems();
                ShowOperationError(
                    "无法恢复文件显示状态，分区记录已保留。\n" +
                    "文件路径和内容均未改动。",
                    "GhostDesk");
                return false;
            }

            if (NotifyChanged())
            {
                return true;
            }

            _model.Items.Insert(
                Math.Min(index, _model.Items.Count),
                item);
            RefreshItems();
            SynchronizeVisibility(item);

            ShowOperationError(
                "配置未保存，分区项目未移除。\n" +
                "\n" + GetSaveErrorText(),
                "GhostDesk");

            return false;
        }

        private bool RestoreLegacyStoredItem(
            DesktopItem item,
            int index,
            string storedPath)
        {
            string destination = null;
            try
            {
                destination = ItemStorage.MoveToDesktop(item);
                StorageSafety.ClearHiddenAttribute(destination);
                if (_manifest != null)
                {
                    _manifest.Remove(storedPath);
                }
            }
            catch (Exception ex)
            {
                ShowOperationError(
                    "无法把文件放回桌面，分区记录已保留。\n" +
                    item.Name + "\n\n" + ex.Message,
                    "GhostDesk");
                return false;
            }

            _model.Items.RemoveAt(index);
            RefreshItems();

            if (NotifyChanged())
            {
                return true;
            }

            _model.Items.Insert(
                Math.Min(index, _model.Items.Count),
                item);
            RefreshItems();
            try
            {
                ItemStorage.RollbackMovedPath(
                    destination,
                    storedPath);
                if (_manifest != null &&
                    !string.IsNullOrEmpty(item.OriginalPath))
                {
                    _manifest.Add(
                        storedPath,
                        item.OriginalPath,
                        Directory.Exists(storedPath));
                }
            }
            catch (Exception ex)
            {
                ShowOperationError(
                    "配置未保存，但文件回滚失败。\n" +
                    "请手动检查：\n" + destination +
                    "\n\n" + ex.Message,
                    "GhostDesk");
            }

            ShowOperationError(
                "配置未保存，分区项目未移除。\n" +
                "\n" + GetSaveErrorText(),
                "GhostDesk");

            return false;
        }

        private bool SynchronizeVisibility(DesktopItem item)
        {
            if (_synchronizeVisibilityCallback == null)
            {
                return true;
            }

            return _synchronizeVisibilityCallback(item);
        }

        private static string GetSaveErrorText()
        {
            Exception error = ConfigStore.LastSaveError;
            return error == null
                ? "配置文件未能写入。"
                : "配置保存错误：" + error.Message;
        }

        private static void ShowMoveWarning()
        {
            if (string.IsNullOrWhiteSpace(ItemStorage.LastMoveWarning))
            {
                return;
            }

            ShowOperationError(
                ItemStorage.LastMoveWarning,
                "GhostDesk");
        }

        private static void ShowOperationError(string message, string title)
        {
            if (string.Equals(
                    Environment.GetEnvironmentVariable(
                        "GHOSTDESK_TEST_SUPPRESS_DIALOGS"),
                    "1",
                    StringComparison.Ordinal))
            {
                return;
            }

            MessageBox.Show(
                message,
                title,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        private static void ShowStorageWarning(string message)
        {
            ShowOperationError(message, "GhostDesk");
        }

        public void AddPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            string normalized = ItemStorage.NormalizePath(path);
            if (string.IsNullOrEmpty(normalized))
            {
                return;
            }

            foreach (DesktopItem existing in DesktopItem.EnumerateLeafItems(_model.Items))
            {
                if (existing != null &&
                    string.Equals(
                        ItemStorage.NormalizePath(existing.Path),
                        normalized,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            string blockReason;
            if (!StorageSafety.TryProbeFree(normalized, out blockReason))
            {
                ShowStorageWarning(
                    "文件正被占用，请关闭相关程序后重试：" + blockReason);
                return;
            }

            // 新语义：只记录引用。
            // - 桌面上的项目：就地加「隐藏」属性（收纳效果），引用原始文件本身。
            // - 桌面以外的项目：在它所在目录创建快捷方式，分区引用这份快捷方式，
            //   绝不改动原始文件，避免重命名/删除操作伤到源文件。
            bool onDesktop = StorageSafety.IsOnUserDesktop(normalized) ||
                StorageSafety.IsOnPublicDesktop(normalized);
            string referencePath = normalized;
            string sourcePath = "";
            if (!onDesktop &&
                !normalized.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                bool createdNewShortcut;
                string shortcutError;
                string linkPath = ItemStorage.CreateShortcutFor(
                    normalized,
                    out createdNewShortcut,
                    out shortcutError);
                if (string.IsNullOrEmpty(linkPath))
                {
                    ShowStorageWarning(
                        "无法为该项目创建快捷方式：\n" + normalized + "\n\n" +
                        (shortcutError ?? ""));
                    return;
                }

                referencePath = linkPath;
                // 只有确实由 GhostDesk 新生成的代建 .lnk 才记录 OriginalPath；
                // 若复用了原目录用户已有的同名 .lnk，则按普通外部快捷方式引用处理，避免后续误删。
                sourcePath = createdNewShortcut ? normalized : "";
            }

            bool wasHidden = onDesktop && ItemStorage.IsHidden(referencePath);
            string hideReason = null;
            bool hiddenOk = true;
            if (onDesktop)
            {
                hiddenOk = StorageSafety.SetHiddenAttribute(
                    referencePath,
                    false,
                    out hideReason);
            }

            DesktopItem addedItem = new DesktopItem
            {
                Type = ItemStorage.InferType(referencePath),
                Path = referencePath,
                OriginalPath = sourcePath,
                Name = ItemStorage.GetDisplayNameForPath(referencePath),
                ExternalReference = false,
                HiddenByGhostDesk = onDesktop && hiddenOk,
                HiddenBeforeGhostDesk = wasHidden
            };
            _model.Items.Add(addedItem);

            RefreshItems();
            if (NotifyChanged())
            {
                // 按当前「显示隐藏文件」开关再同步一次（失败不阻塞收纳）
                SynchronizeVisibility(addedItem);

                if (!hiddenOk)
                {
                    // 公共桌面（所有用户共用）的图标 ACL 只给普通用户读权限，
                    // 隐藏属性改不了。这里不拦收纳，也不引导用户去提权——
                    // 程序一旦以管理员身份运行，系统 UIPI 会挡掉资源管理器的拖放，
                    // 用户就彻底拖不进来了。
                    ShowStorageWarning(
                        StorageSafety.IsOnPublicDesktop(normalized)
                            ? "已加入分区。这个图标在公共桌面（所有用户共用），普通权限改不了它的隐藏属性，所以桌面上的图标会继续显示。"
                            : "已加入分区，但隐藏桌面图标失败：\n" + normalized + "\n\n" + hideReason);
                }

                return;
            }

            _model.Items.Remove(addedItem);
            RefreshItems();
            if (hiddenOk && !wasHidden && onDesktop)
            {
                StorageSafety.ClearHiddenAttribute(referencePath);
            }

            ShowOperationError(
                "配置未保存，收纳操作已回滚。\n\n" + GetSaveErrorText(),
                "GhostDesk");
        }

        public void SetHidden(bool hidden, double fadeSeconds)
        {
            double target = hidden ? HiddenOpacity : 1.0;
            Visibility targetVisibility = hidden ? Visibility.Hidden : Visibility.Visible;
            if (_hidden == hidden)
            {
                if (_opacityAnimationRunning ||
                    (Math.Abs(Opacity - target) < 0.001 && Visibility == targetVisibility))
                {
                    return;
                }
            }

            int generation = ++_opacityAnimationGeneration;
            BeginAnimation(OpacityProperty, null);

            _hidden = hidden;
            IsHitTestVisible = !hidden;

            if (!hidden)
            {
                Visibility = Visibility.Visible;
            }

            if (fadeSeconds <= 0.001)
            {
                CacheMode = null;
                Opacity = target;
                _opacityAnimationRunning = false;
                Visibility = targetVisibility;
                return;
            }

            _opacityAnimationRunning = true;
            CacheMode = FadeBitmapCache;

            DoubleAnimation animation = new DoubleAnimation(
                target,
                TimeSpan.FromSeconds(fadeSeconds));
            animation.FillBehavior = FillBehavior.HoldEnd;
            animation.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            Timeline.SetDesiredFrameRate(animation, 60);
            animation.Completed += delegate
            {
                if (generation != _opacityAnimationGeneration)
                {
                    return;
                }

                BeginAnimation(OpacityProperty, null);
                CacheMode = null;
                Opacity = target;
                _opacityAnimationRunning = false;
                if (hidden)
                {
                    Visibility = Visibility.Hidden;
                }
            };
            BeginAnimation(OpacityProperty, animation);
        }

        private void BuildUi()
        {
            _rootGrid = new Grid();
            _firstRow = new RowDefinition { Height = GridLength.Auto };
            _secondRow = new RowDefinition { Height = new GridLength(1, GridUnitType.Star) };
            _firstColumn = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            _secondColumn = new ColumnDefinition { Width = new GridLength(0) };
            _headerRow = _firstRow;
            _contentRow = new RowDefinition { Height = new GridLength(1, GridUnitType.Star) };
            _headerColumn = _firstColumn;
            _contentColumn = _secondColumn;
            _rootGrid.RowDefinitions.Add(_firstRow);
            _rootGrid.RowDefinitions.Add(_secondRow);
            _rootGrid.ColumnDefinitions.Add(_firstColumn);
            _rootGrid.ColumnDefinitions.Add(_secondColumn);

            _header = new Border();
            _header.Height = 34;
            _header.Margin = new Thickness(0, 0, 0, 6);
            _header.Padding = new Thickness(9, 0, 9, 0);
            _header.Background = CreateBrush(Color.FromArgb(24, 255, 255, 255));
            _header.CornerRadius = new CornerRadius(7);
            _header.Cursor = Cursors.SizeAll;
            _header.MouseLeftButtonDown += Header_MouseLeftButtonDown;
            _header.MouseLeftButtonUp += Header_MouseLeftButtonUp;
            _header.MouseMove += Header_MouseMove;
            _header.MouseEnter += Header_MouseEnter;
            _header.MouseLeave += Child_MouseLeave;
            _header.LostMouseCapture += delegate { if (_moving) { FinishRegionMove(); } };

            Grid headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _titleText = new TextBlock();
            _titleText.Text = _model.Name;
            _titleText.FontSize = 12;
            _titleText.FontWeight = FontWeights.SemiBold;
            _titleText.Foreground = CreateBrush(Color.FromArgb(245, 255, 255, 255));
            _titleText.VerticalAlignment = VerticalAlignment.Center;
            _titleText.HorizontalAlignment = HorizontalAlignment.Left;
            _titleText.MinWidth = 72;
            _titleText.MaxWidth = 260;
            _titleText.Padding = new Thickness(0, 0, 10, 0);
            _titleText.TextTrimming = TextTrimming.CharacterEllipsis;
            _titleText.Cursor = Cursors.SizeAll;
            _titleText.MouseLeftButtonDown += Title_MouseLeftButtonDown;
            Grid.SetColumn(_titleText, 0);
            _headerGrid = headerGrid;
            headerGrid.Children.Add(_titleText);

            _headerDragArea = new Border();
            _headerDragArea.Background = Brushes.Transparent;
            _headerDragArea.HorizontalAlignment = HorizontalAlignment.Stretch;
            _headerDragArea.VerticalAlignment = VerticalAlignment.Stretch;
            _headerDragArea.Cursor = Cursors.SizeAll;
            _headerDragArea.MouseLeftButtonDown += Header_MouseLeftButtonDown;
            Grid.SetColumn(_headerDragArea, 1);
            headerGrid.Children.Add(_headerDragArea);

            _launchButton = new Button();
            _launchButton.Width = 26;
            _launchButton.Height = 26;
            _launchButton.Margin = new Thickness(5, 0, 2, 0);
            _launchButton.Padding = new Thickness(0);
            _launchButton.Focusable = false;
            _launchButton.IsTabStop = false;
            _launchButton.FocusVisualStyle = null;
            _launchButton.Cursor = Cursors.Hand;
            _launchButton.Background = Brushes.Transparent;
            _launchButton.BorderThickness = new Thickness(0);
            _launchButton.ToolTip = "一键启动";

            TextBlock launchGlyph = new TextBlock();
            launchGlyph.Text = "▶";
            launchGlyph.FontSize = 11;
            launchGlyph.Foreground = CreateBrush(Color.FromArgb(230, 255, 255, 255));
            launchGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            launchGlyph.VerticalAlignment = VerticalAlignment.Center;
            _launchButton.Content = launchGlyph;
            _launchButton.MouseEnter += LaunchButton_MouseEnter;
            _launchButton.MouseLeave += LaunchButton_MouseLeave;
            _launchButton.Click += LaunchButton_Click;
            Grid.SetColumn(_launchButton, 2);
            headerGrid.Children.Add(_launchButton);

            _collapseButton = new Button();
            _collapseButton.Width = 26;
            _collapseButton.Height = 26;
            _collapseButton.Margin = new Thickness(2, 0, 2, 0);
            _collapseButton.Padding = new Thickness(0);
            _collapseButton.Focusable = false;
            _collapseButton.IsTabStop = false;
            _collapseButton.FocusVisualStyle = null;
            _collapseButton.Cursor = Cursors.Hand;
            _collapseButton.Background = Brushes.Transparent;
            _collapseButton.BorderThickness = new Thickness(0);
            _collapseButton.ToolTip = null;

            _collapseGlyph = new TextBlock();
            _collapseGlyph.Text = "▾";
            _collapseGlyph.FontSize = 13;
            _collapseGlyph.Foreground = CreateBrush(Color.FromArgb(220, 255, 255, 255));
            _collapseGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            _collapseGlyph.VerticalAlignment = VerticalAlignment.Center;
            _collapseButton.Content = _collapseGlyph;
            _collapseButton.MouseEnter += CollapseButton_MouseEnter;
            _collapseButton.MouseLeave += CollapseButton_MouseLeave;
            _collapseButton.Click += CollapseButton_Click;
            Grid.SetColumn(_collapseButton, 3);
            headerGrid.Children.Add(_collapseButton);

            _header.Child = headerGrid;
            Grid.SetRow(_header, 0);
            Grid.SetColumn(_header, 0);
            Grid.SetColumnSpan(_header, 2);
            _rootGrid.Children.Add(_header);

            ScrollViewer scroll = new ScrollViewer();
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            scroll.CanContentScroll = false;
            scroll.Padding = new Thickness(1);
            scroll.Focusable = false;
            scroll.IsTabStop = false;
            scroll.FocusVisualStyle = null;
            Grid.SetRow(scroll, 1);
            Grid.SetColumn(scroll, 0);
            Grid.SetColumnSpan(scroll, 2);
            _itemsScroll = scroll;

            _itemsHost = new RegionItemsPanel(_model);
            _itemsHost.Margin = new Thickness(2);
            _itemsHost.Focusable = false;
            _itemsHost.FocusVisualStyle = null;
            scroll.Content = _itemsHost;
            _rootGrid.Children.Add(scroll);

            _shellGrid = new Grid();
            _surfaceBorder = new Border
            {
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(1),
                SnapsToDevicePixels = true
            };
            _shellGrid.Children.Add(_surfaceBorder);

            _rootGrid.Margin = _contentPadding;
            _rootGrid.ClipToBounds = true;
            _shellGrid.Children.Add(_rootGrid);

            AddResizeThumbs();

            Child = _shellGrid;
            ContextMenu = BuildRegionMenu();
            RefreshLaunchButton();
            RefreshItems();

            DragOver += Region_DragOver;
            Drop += Region_Drop;
            MouseEnter += Region_MouseEnter;
            MouseLeave += Region_MouseLeave;
            ContextMenuOpening += Region_ContextMenuOpening;
            ContextMenuClosing += Region_ContextMenuClosing;
            SizeChanged += delegate { UpdateCollapsedTitleMaxWidth(); };
        }

        private void Region_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            SetInteraction(true);
        }

        private void Region_ContextMenuClosing(object sender, ContextMenuEventArgs e)
        {
            SetInteraction(false);
            Dispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new Action(delegate
                {
                    if (_autoExpanded &&
                        !_pinnedExpanded &&
                        !_interactionActive &&
                        _modalDialogDepth == 0 &&
                        !IsCursorInsideRegion() &&
                        !HasOpenContextMenu)
                    {
                        CollapseTemporary();
                    }
                }));
        }

        private ContextMenu BuildRegionMenu()
        {
            ContextMenu menu = new ContextMenu();
            menu.StaysOpen = false;
            GlassTheme.ApplyContextMenuStyle(menu);

            MenuItem addFile = new MenuItem { Header = "添加快捷方式..." };
            addFile.Click += AddFile_Click;
            menu.Items.Add(addFile);

            MenuItem addFolder = new MenuItem { Header = "添加文件夹..." };
            addFolder.Click += AddFolder_Click;
            menu.Items.Add(addFolder);

            MenuItem addScanned = new MenuItem { Header = "批量添加快捷方式..." };
            addScanned.Click += AddScannedApps_Click;
            menu.Items.Add(addScanned);

            MenuItem create = new MenuItem { Header = "新建" };
            MenuItem createGroup = new MenuItem { Header = "图标分组..." };
            createGroup.Click += CreateEmptyGroup_Click;
            create.Items.Add(createGroup);

            MenuItem createFolder = new MenuItem { Header = "文件夹" };
            createFolder.Click += NewFolder_Click;
            create.Items.Add(createFolder);

            MenuItem createTextDocument = new MenuItem { Header = "文本文档" };
            createTextDocument.Click += NewTextDocument_Click;
            create.Items.Add(createTextDocument);
            menu.Items.Add(create);

            menu.Items.Add(new Separator());

            // 材质自定义尚未验收，先不放出入口
            if (MaterialUiEnabled)
            {
                MenuItem material = new MenuItem { Header = "外观材质..." };
                material.Click += Material_Click;
                menu.Items.Add(material);
            }
            MenuItem dock = new MenuItem { Header = "贴边方向" };
            AddDockAnchorOption(dock, "自动判断", RegionConfig.DockAnchorAuto);
            AddDockAnchorOption(dock, "固定在上边", RegionConfig.DockTop);
            AddDockAnchorOption(dock, "固定在下边", RegionConfig.DockBottom);
            AddDockAnchorOption(dock, "固定在左边", RegionConfig.DockLeft);
            AddDockAnchorOption(dock, "固定在右边", RegionConfig.DockRight);
            dock.Items.Add(new Separator());
            AddDockAnchorOption(dock, "不贴边（自由停放）", RegionConfig.DockAnchorFree);
            menu.Items.Add(dock);
            menu.Opened += delegate { RefreshDockAnchorChecks(dock); };

            MenuItem layout = new MenuItem { Header = "图标排列" };
            MenuItem layoutAuto = new MenuItem
            {
                Header = "自动排序（拖动停留可固定）",
                IsCheckable = true
            };
            layoutAuto.Click += delegate { SetIconLayoutMode(RegionConfig.LayoutAuto); };
            layout.Items.Add(layoutAuto);

            MenuItem layoutFree = new MenuItem
            {
                Header = "固定摆放（随拖随放）",
                IsCheckable = true
            };
            layoutFree.Click += delegate { SetIconLayoutMode(RegionConfig.LayoutFree); };
            layout.Items.Add(layoutFree);

            layout.Items.Add(new Separator());

            MenuItem tidyAuto = new MenuItem { Header = "一键整理（全部恢复自动排序）" };
            tidyAuto.Click += delegate { TidyAutoSortItems(); };
            layout.Items.Add(tidyAuto);
            menu.Items.Add(layout);
            menu.Opened += delegate
            {
                bool free = _model.IsFreeLayout;
                layoutAuto.IsChecked = !free;
                layoutFree.IsChecked = free;
            };

            menu.Items.Add(new Separator());

            MenuItem rename = new MenuItem { Header = "重命名" };
            rename.Click += Rename_Click;
            menu.Items.Add(rename);

            MenuItem remove = new MenuItem { Header = "删除分区" };
            remove.Click += Remove_Click;
            menu.Items.Add(remove);

            return menu;
        }

        private void ShowExtensions_Click(object sender, RoutedEventArgs e)
        {
            MenuItem item = sender as MenuItem;
            if (item == null)
            {
                return;
            }

            _model.ShowExtensions = item.IsChecked ? "true" : "false";
            RefreshItems();
            NotifyChanged();
        }

        private void AddFile_Click(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog();
            dialog.Title = "选择文件或快捷方式";
            dialog.Filter = "所有文件 (*.*)|*.*";
            dialog.Multiselect = true;
            Window owner = Window.GetWindow(this);
            bool? result;
            BeginModalDialog();
            try
            {
                result = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
            }
            finally
            {
                EndModalDialog();
            }

            if (result == true)
            {
                foreach (string file in dialog.FileNames)
                {
                    AddPath(file);
                }
            }
        }

        private void AddFolder_Click(object sender, RoutedEventArgs e)
        {
            string selected;
            BeginModalDialog();
            try
            {
                selected = PickFolder(Window.GetWindow(this), "选择要加入分区的文件夹");
            }
            finally
            {
                EndModalDialog();
            }

            if (!string.IsNullOrEmpty(selected))
            {
                AddPath(selected);
            }
        }

        /// <summary>扫描开始菜单和桌面，批量添加快捷方式。</summary>
        private void AddScannedApps_Click(object sender, RoutedEventArgs e)
        {
            List<ScannedShortcut> scanned;
            try
            {
                scanned = AppScanner.Scan();
            }
            catch (Exception ex)
            {
                ShowOperationError(
                    "扫描快捷方式失败：\n\n" + ex.Message,
                    "GhostDesk");
                return;
            }

            if (scanned.Count == 0)
            {
                ShowOperationError(
                    "没有在开始菜单或桌面上找到可添加的快捷方式。",
                    "GhostDesk");
                return;
            }

            Window owner = Window.GetWindow(this);
            AppPickerWindow picker = new AppPickerWindow(scanned);
            if (owner != null && !ReferenceEquals(owner, this))
            {
                picker.Owner = owner;
            }

            bool? accepted;
            BeginModalDialog();
            try
            {
                accepted = picker.ShowDialog();
            }
            finally
            {
                EndModalDialog();
            }

            if (accepted != true)
            {
                return;
            }

            foreach (string path in picker.SelectedPaths)
            {
                AddPath(path);
            }
        }

        private void Material_Click(object sender, RoutedEventArgs e)
        {
            if (_materialEditor != null)
            {
                BeginModalDialog();
                try
                {
                    _materialEditor(_model);
                }
                finally
                {
                    EndModalDialog();
                }
            }
        }
        private void AddDockAnchorOption(MenuItem parent, string header, string anchor)
        {
            MenuItem option = new MenuItem();
            option.Header = header;
            option.Tag = anchor;
            option.IsCheckable = true;
            option.Click += DockAnchor_Click;
            parent.Items.Add(option);
        }

        /// <summary>
        /// 「自动判断」按拖放位置自动贴边并跟随标题朝向；
        /// 「固定在上/下/左/右」真正贴靠到对应边；「不贴边」彻底自由停放。
        /// </summary>
        private void DockAnchor_Click(object sender, RoutedEventArgs e)
        {
            MenuItem option = sender as MenuItem;
            if (option == null)
            {
                return;
            }

            string value = ConfigStore.NormalizeDockAnchor(option.Tag as string);
            double previousWidth = double.IsNaN(Width) || Width <= 0 ? ActualWidth : Width;
            double previousHeight = double.IsNaN(Height) || Height <= 0 ? ActualHeight : Height;

            if (string.Equals(value, RegionConfig.DockAnchorAuto, StringComparison.Ordinal))
            {
                _model.DockAnchor = RegionConfig.DockAnchorAuto;
                _model.TitleSide = "";
            }
            else if (string.Equals(value, RegionConfig.DockAnchorFree, StringComparison.Ordinal))
            {
                _model.DockAnchor = RegionConfig.DockAnchorFree;
                _model.TitleSide = "";
                _model.DockEdge = RegionConfig.DockNone;
                _model.DockOrder = 0;
            }
            else
            {
                _model.DockAnchor = value;
                _model.TitleSide = value;
                _model.DockEdge = value;
            }

            MenuItem parent = option.Parent as MenuItem;
            if (parent != null)
            {
                RefreshDockAnchorChecks(parent);
            }

            UpdateDockChrome();
            if (_collapsed)
            {
                ApplyCollapsedDimensions();
            }
            else
            {
                Width = _expandedWidth;
                Height = _expandedHeight;
            }

            if (_dockAnchorChangedCallback != null)
            {
                _dockAnchorChangedCallback(this);
            }
            else
            {
                KeepDockedEdgeAfterResize(previousWidth, previousHeight);
            }

            NotifyLayoutChanged();
            NotifyChanged();
        }

        private void RefreshDockAnchorChecks(MenuItem dock)
        {
            if (dock == null)
            {
                return;
            }

            string anchor = ConfigStore.NormalizeDockAnchor(_model.DockAnchor);

            foreach (object entry in dock.Items)
            {
                MenuItem option = entry as MenuItem;
                if (option == null)
                {
                    continue;
                }

                string value = ConfigStore.NormalizeDockAnchor(option.Tag as string);
                option.IsChecked = string.Equals(anchor, value, StringComparison.Ordinal);
            }
        }        private sealed class WindowOwnerHandle : System.Windows.Forms.IWin32Window
        {
            private readonly IntPtr _handle;

            public WindowOwnerHandle(IntPtr handle)
            {
                _handle = handle;
            }

            public IntPtr Handle
            {
                get { return _handle; }
            }
        }

        /// <summary>
        /// 弹出文件夹选择框，并保证它显示在 GhostDesk 的置顶窗口之上。
        /// </summary>
        private static string PickFolder(Window owner, string description)
        {
            bool restoreTopmost = false;
            try
            {
                using (System.Windows.Forms.FolderBrowserDialog dialog =
                    new System.Windows.Forms.FolderBrowserDialog())
                {
                    dialog.Description = description;
                    dialog.ShowNewFolderButton = false;

                    System.Windows.Forms.IWin32Window ownerHandle = null;
                    if (owner != null)
                    {
                        // 置顶窗口会盖住对话框，弹框期间临时取消置顶
                        if (owner.Topmost)
                        {
                            owner.Topmost = false;
                            restoreTopmost = true;
                        }

                        IntPtr handle = new System.Windows.Interop.WindowInteropHelper(owner).Handle;
                        if (handle != IntPtr.Zero)
                        {
                            ownerHandle = new WindowOwnerHandle(handle);
                        }
                    }

                    System.Windows.Forms.DialogResult result = ownerHandle == null
                        ? dialog.ShowDialog()
                        : dialog.ShowDialog(ownerHandle);

                    if (result != System.Windows.Forms.DialogResult.OK)
                    {
                        return null;
                    }

                    return dialog.SelectedPath;
                }
            }
            finally
            {
                if (restoreTopmost && owner != null)
                {
                    owner.Topmost = true;
                }
            }
        }

        private void NewFolder_Click(object sender, RoutedEventArgs e)
        {
            CreateDesktopItem("新建文件夹", "", true);
        }

        private void NewTextDocument_Click(object sender, RoutedEventArgs e)
        {
            CreateDesktopItem("新建文本文档", ".txt", false);
        }

        private void CreateDesktopItem(string baseName, string extension, bool isFolder)
        {
            try
            {
                string path = ItemStorage.CreateUniqueDesktopItemPath(
                    baseName,
                    extension,
                    isFolder);
                AddPath(path);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "新建项目失败：\n" + ex.Message,
                    "GhostDesk",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void Rename_Click(object sender, RoutedEventArgs e)
        {
            BeginRename();
        }

        private void Title_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                BeginRename();
                e.Handled = true;
            }
            else
            {
                BeginHeaderDrag(e);
            }
        }

        private void BeginRename()
        {
            if (IsVerticalDock())
            {
                BeginVerticalRenameDialog();
                return;
            }

            if (_renameBox != null)
            {
                return;
            }

            DesktopWindow owner = Window.GetWindow(this) as DesktopWindow;
            if (owner != null)
            {
                owner.SetKeyboardEditing(true);
            }
            SetInteraction(true);
            _titleText.Visibility = Visibility.Collapsed;

            _renameBox = new TextBox();
            _renameBox.Text = _model.Name;
            _renameBox.FontSize = 12;
            _renameBox.VerticalContentAlignment = VerticalAlignment.Center;
            _renameBox.Background = CreateBrush(Color.FromArgb(46, 255, 255, 255));
            _renameBox.Foreground = Brushes.White;
            _renameBox.BorderBrush = CreateBrush(Color.FromArgb(180, 210, 232, 255));
            _renameBox.CaretBrush = Brushes.White;
            _renameBox.Margin = new Thickness(0, 2, 8, 2);
            _renameBox.KeyDown += RenameBox_KeyDown;
            _renameBox.LostFocus += RenameBox_LostFocus;
            _renameBox.PreviewMouseLeftButtonDown += RenameBox_PreviewMouseLeftButtonDown;
            _renameBox.Loaded += delegate
            {
                FocusRenameBox();
                _renameBox.SelectAll();
            };

            Grid.SetColumn(_renameBox, 0);
            _headerGrid.Children.Add(_renameBox);
        }

        private void FocusRenameBox()
        {
            if (_renameBox == null)
            {
                return;
            }

            _renameBox.Focusable = true;
            _renameBox.IsTabStop = true;
            Keyboard.Focus(_renameBox);
            Window owner = Window.GetWindow(this);
            if (owner != null)
            {
                FocusManager.SetFocusedElement(owner, _renameBox);
            }

            HwndSource source = PresentationSource.FromVisual(_renameBox) as HwndSource;
            if (source != null && source.Handle != IntPtr.Zero)
            {
                NativeMethods.SetFocus(source.Handle);
            }

            _renameBox.Focus();
            _renameBox.CaretIndex = _renameBox.Text.Length;
        }

        private void RenameBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitRename();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CancelRename();
                e.Handled = true;
            }
        }

        private void CommitRename()
        {
            if (_renameBox == null)
            {
                return;
            }

            string value = _renameBox.Text;
            EndRename();
            if (!string.IsNullOrWhiteSpace(value))
            {
                value = value.Trim();
                if (value != _model.Name)
                {
                    _model.Name = value;
                    RefreshTitleText();
                    NotifyChanged();
                }
            }
        }

        private void BeginVerticalRenameDialog()
        {
            GlassPromptWindow dialog = new GlassPromptWindow(
                "重命名分区",
                new GlassPromptField
                {
                    Label = "分区名称",
                    Value = _model.Name ?? ""
                });
            Window owner = Window.GetWindow(this);
            if (owner != null)
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }

            BeginModalDialog();
            bool? result;
            try
            {
                result = dialog.ShowDialog();
            }
            finally
            {
                EndModalDialog();
            }

            if (result != true)
            {
                return;
            }

            string[] values = dialog.GetValues();
            string value = values.Length > 0 ? (values[0] ?? "").Trim() : "";
            if (!string.IsNullOrWhiteSpace(value) && value != _model.Name)
            {
                _model.Name = value;
                RefreshTitleText();
                NotifyChanged();
            }
        }

        private void CancelRename()
        {
            EndRename();
        }

        private void EndRename()
        {
            if (_renameBox == null)
            {
                return;
            }

            TextBox box = _renameBox;
            _renameBox = null;
            box.LostFocus -= RenameBox_LostFocus;
            box.KeyDown -= RenameBox_KeyDown;
            box.PreviewMouseLeftButtonDown -= RenameBox_PreviewMouseLeftButtonDown;
            _headerGrid.Children.Remove(box);
            _titleText.Visibility = Visibility.Visible;
            SetInteraction(false);
            DesktopWindow owner = Window.GetWindow(this) as DesktopWindow;
            if (owner != null)
            {
                owner.SetKeyboardEditing(false);
            }
            if (!IsMouseOver)
            {
                SetHover(false);
            }
        }

        private void RenameBox_LostFocus(object sender, RoutedEventArgs e)
        {
            CommitRename();
        }

        private void RenameBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_renameBox != null && !_renameBox.IsKeyboardFocusWithin)
            {
                _renameBox.Focus();
                _renameBox.CaretIndex = _renameBox.Text.Length;
            }
        }

        public void ReleaseInteractionState()
        {
            CancelPendingGroupHover();
            CloseOpenGroupWindow();
            StopCollapseWatch();
            CancelReorderFrame();

            if (_renameBox != null)
            {
                CancelRename();
            }

            if (_internalDragActive)
            {
                EndInternalDrag();
            }

            if (_moving)
            {
                _moving = false;
                _header.ReleaseMouseCapture();
                Mouse.OverrideCursor = null;
            }

            _resizing = false;
            _activeResizeEdges = ResizeEdgeFlags.None;

            CloseOpenContextMenus();

            SetInteraction(false);
            SetHover(false);
        }

        public void CloseOpenContextMenus()
        {
            ContextMenu menu = ContextMenu;
            if (menu != null && menu.IsOpen)
            {
                menu.IsOpen = false;
            }

            foreach (UIElement child in _itemsHost.Children)
            {
                DesktopItemControl item = child as DesktopItemControl;
                if (item != null && item.ContextMenu != null && item.ContextMenu.IsOpen)
                {
                    item.ContextMenu.IsOpen = false;
                }
            }
        }

        public void CommitActiveRename()
        {
            if (_renameBox != null)
            {
                CommitRename();
            }
        }

        private void CollapseButton_Click(object sender, RoutedEventArgs e)
        {
            // 以「已保存的收纳状态」为准取反：
            // 鼠标悬停可能让分区临时展开，按瞬时状态判断会把偏好存反，重启就复原了。
            bool collapseNow = !_model.Collapsed;
            _autoExpanded = false;
            _pinnedExpanded = !collapseNow;
            if (!collapseNow)
            {
                _lastAutoExpandUtc = DateTime.UtcNow;
                StopCollapseWatch();
            }

            SetCollapsedPreference(collapseNow);
        }

        /// <summary>收起/展开并把结果记为分区偏好（会写进配置）。</summary>
        private void SetCollapsedPreference(bool collapsed)
        {
            bool preferenceChanged = _model.Collapsed != collapsed;
            if (preferenceChanged)
            {
                _model.Collapsed = collapsed;
            }

            if (_collapsed != collapsed)
            {
                SetCollapsed(collapsed);
            }

            if (preferenceChanged)
            {
                NotifyChanged();
            }
        }

        private void CollapseButton_MouseEnter(object sender, MouseEventArgs e)
        {
            if (_collapsed)
            {
                _autoExpanded = true;
                SetCollapsed(false);
            }
        }

        private void CollapseButton_MouseLeave(object sender, MouseEventArgs e)
        {
        }

        private void Header_MouseEnter(object sender, MouseEventArgs e)
        {
            SetHover(true);
            if (_collapsed &&
                string.Equals(
                    _collapseHoverTrigger,
                    AppConfig.CollapseHoverRow,
                    StringComparison.Ordinal))
            {
                _autoExpanded = true;
                SetCollapsed(false);
            }
        }

        private void SetCollapsed(bool collapsed)
        {
            if (_collapsed == collapsed)
            {
                return;
            }

            if (collapsed)
            {
                CancelPendingGroupHover();
                CloseOpenGroupWindow();
            }

            // 收起 / 展开会改变分区宽度或高度：先记下变化前的尺寸，
            // 变完后让原本贴着屏幕某条边的分区继续贴着那条边（贴右的最明显：
            // 宽度从 400 变 44 时若不动 Left，窄条会往左缩进去一截）。
            double previousWidth = double.IsNaN(Width) ? _expandedWidth : Width;
            double previousHeight = double.IsNaN(Height) ? _expandedHeight : Height;

            if (!_collapsed)
            {
                _expandedWidth = Math.Max(96.0, Width);
                _expandedHeight = Math.Max(72.0, Height);
            }

            _collapsed = collapsed;
            if (collapsed)
            {
                _autoExpanded = false;
                StopCollapseWatch();
                UpdateDockChrome();
                ApplyCollapsedDimensions();
            }
            else
            {
                _lastAutoExpandUtc = DateTime.UtcNow;
                UpdateDockChrome();
                Width = _expandedWidth;
                Height = _expandedHeight;
                StartCollapseWatch();
            }

            KeepDockedEdgeAfterResize(previousWidth, previousHeight);

            NotifyLayoutChanged();
        }

        /// <summary>取工作区；桌面层没注入时返回 false。</summary>
        private bool TryGetWorkspace(out Rect work)
        {
            work = Rect.Empty;
            if (_workspaceProvider == null)
            {
                return false;
            }

            try
            {
                Rect value = _workspaceProvider();
                if (value.Width <= 0.0 || value.Height <= 0.0)
                {
                    return false;
                }

                work = value;
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 尺寸变化后保持锚边：
        /// 1) 标题在右边/底边时，收起/展开始终以标题所在边为锚点向内伸缩（即使未贴边也不会跳到对侧）；
        /// 2) 已贴边或处于自动贴边边缘带内时（非 DockAnchorFree），重新贴齐工作区对应边。
        /// </summary>
        private void KeepDockedEdgeAfterResize(
            double previousWidth,
            double previousHeight,
            bool anchorTitleEdge = true)
        {
            double width = double.IsNaN(Width) ? ActualWidth : Width;
            double height = double.IsNaN(Height) ? ActualHeight : Height;
            if (width <= 0.0 || height <= 0.0 || previousWidth <= 0.0 || previousHeight <= 0.0)
            {
                return;
            }

            double left = Canvas.GetLeft(this);
            if (double.IsNaN(left))
            {
                left = _model.X;
            }

            double top = Canvas.GetTop(this);
            if (double.IsNaN(top))
            {
                top = _model.Y;
            }

            double x = left;
            double y = top;

            if (anchorTitleEdge)
            {
                string titleSide = GetTitleSide();
                if (string.Equals(titleSide, RegionConfig.DockRight, StringComparison.Ordinal))
                {
                    x = left + previousWidth - width;
                }
                else if (string.Equals(titleSide, RegionConfig.DockBottom, StringComparison.Ordinal))
                {
                    y = top + previousHeight - height;
                }
            }

            Rect work;
            bool hasWork = TryGetWorkspace(out work);
            string anchor = ConfigStore.NormalizeDockAnchor(_model.DockAnchor);
            if (hasWork && !string.Equals(anchor, RegionConfig.DockAnchorFree, StringComparison.Ordinal))
            {
                string dockEdge = (_model.DockEdge ?? "").Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(dockEdge) &&
                    (string.Equals(anchor, RegionConfig.DockLeft, StringComparison.Ordinal) ||
                     string.Equals(anchor, RegionConfig.DockRight, StringComparison.Ordinal) ||
                     string.Equals(anchor, RegionConfig.DockTop, StringComparison.Ordinal) ||
                     string.Equals(anchor, RegionConfig.DockBottom, StringComparison.Ordinal)))
                {
                    dockEdge = anchor;
                }

                bool anchorLeft = string.Equals(dockEdge, RegionConfig.DockLeft, StringComparison.Ordinal);
                bool anchorRight = string.Equals(dockEdge, RegionConfig.DockRight, StringComparison.Ordinal);
                bool anchorTop = string.Equals(dockEdge, RegionConfig.DockTop, StringComparison.Ordinal);
                bool anchorBottom = string.Equals(dockEdge, RegionConfig.DockBottom, StringComparison.Ordinal);

                if (!anchorLeft && !anchorRight && !anchorTop && !anchorBottom)
                {
                    const double band = 16.0;
                    anchorLeft = Math.Abs(left - work.Left) <= band;
                    anchorRight = Math.Abs(left + previousWidth - work.Right) <= band;
                    anchorTop = Math.Abs(top - work.Top) <= band;
                    anchorBottom = Math.Abs(top + previousHeight - work.Bottom) <= band;
                }

                if (anchorRight)
                {
                    x = work.Right - width;
                }
                else if (anchorLeft)
                {
                    x = work.Left;
                }

                if (anchorBottom)
                {
                    y = work.Bottom - height;
                }
                else if (anchorTop)
                {
                    y = work.Top;
                }
            }

            if (hasWork)
            {
                double maxX = Math.Max(work.Left, work.Right - width);
                double maxY = Math.Max(work.Top, work.Bottom - height);
                x = Math.Max(work.Left, Math.Min(maxX, x));
                y = Math.Max(work.Top, Math.Min(maxY, y));
            }

            if (Math.Abs(x - left) < 0.5 && Math.Abs(y - top) < 0.5)
            {
                return;
            }

            ApplyPosition(Math.Max(0.0, x), Math.Max(0.0, y));
        }

        private void ApplyCollapsedDimensions()
        {
            if (IsVerticalDock())
            {
                Width = 44.0;
                Height = Math.Max(72.0, _expandedHeight);
                return;
            }

            Width = Math.Max(96.0, _expandedWidth);
            double headerHeight = _header.ActualHeight > 1.0
                ? _header.ActualHeight
                : 34.0;
            Height = Math.Ceiling(
                headerHeight +
                _contentPadding.Top +
                _contentPadding.Bottom +
                2.0 +
                6.0);
        }

        /// <summary>标题实际朝向：手动指定优先，未指定时跟随贴边方向。</summary>
        private string GetTitleSide()
        {
            string side = ConfigStore.NormalizeTitleSide(_model.TitleSide);
            return string.IsNullOrEmpty(side)
                ? (_model.DockEdge ?? RegionConfig.DockNone)
                : side;
        }

        private bool IsVerticalDock()
        {
            string side = GetTitleSide();
            return string.Equals(side, RegionConfig.DockLeft, StringComparison.Ordinal) ||
                string.Equals(side, RegionConfig.DockRight, StringComparison.Ordinal);
        }

        internal static string FormatVerticalTitle(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "";
            }

            List<string> lines = new List<string>();
            int i = 0;
            while (i < name.Length)
            {
                char ch = name[i];
                if (char.IsWhiteSpace(ch))
                {
                    i++;
                    continue;
                }

                if (IsAsciiAlnum(ch))
                {
                    int start = i;
                    while (i < name.Length && IsAsciiAlnum(name[i]))
                    {
                        i++;
                    }

                    int runLen = i - start;
                    if (runLen <= 2)
                    {
                        lines.Add(name.Substring(start, runLen));
                    }
                    else
                    {
                        for (int j = start; j < i; j++)
                        {
                            lines.Add(name[j].ToString());
                        }
                    }
                    continue;
                }

                if (char.IsHighSurrogate(ch) && i + 1 < name.Length && char.IsLowSurrogate(name[i + 1]))
                {
                    lines.Add(name.Substring(i, 2));
                    i += 2;
                    continue;
                }

                lines.Add(ch.ToString());
                i++;
            }

            return string.Join("\n", lines.ToArray());
        }

        private static bool IsAsciiAlnum(char ch)
        {
            return (ch >= 'a' && ch <= 'z') ||
                (ch >= 'A' && ch <= 'Z') ||
                (ch >= '0' && ch <= '9');
        }

        private void RefreshTitleText()
        {
            if (_titleText == null)
            {
                return;
            }

            _titleText.Text = IsVerticalDock()
                ? FormatVerticalTitle(_model.Name)
                : (_model.Name ?? "");
        }

        private void AddResizeThumbs()
        {
            if (_shellGrid == null)
            {
                return;
            }

            _resizeThumbs.Clear();
            // 四条边先添加，四个角后添加确保角落热区优先命中
            AddSingleResizeThumb(ResizeEdgeFlags.Left, 7, double.NaN, HorizontalAlignment.Left, VerticalAlignment.Stretch, new Thickness(0, 12, 0, 12), Cursors.SizeWE);
            AddSingleResizeThumb(ResizeEdgeFlags.Right, 7, double.NaN, HorizontalAlignment.Right, VerticalAlignment.Stretch, new Thickness(0, 12, 0, 12), Cursors.SizeWE);
            AddSingleResizeThumb(ResizeEdgeFlags.Top, double.NaN, 5, HorizontalAlignment.Stretch, VerticalAlignment.Top, new Thickness(12, 0, 12, 0), Cursors.SizeNS);
            AddSingleResizeThumb(ResizeEdgeFlags.Bottom, double.NaN, 8, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, new Thickness(12, 0, 12, 0), Cursors.SizeNS);

            AddSingleResizeThumb(ResizeEdgeFlags.Top | ResizeEdgeFlags.Left, 12, 12, HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(0), Cursors.SizeNWSE);
            AddSingleResizeThumb(ResizeEdgeFlags.Top | ResizeEdgeFlags.Right, 12, 12, HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0), Cursors.SizeNESW);
            AddSingleResizeThumb(ResizeEdgeFlags.Bottom | ResizeEdgeFlags.Left, 14, 14, HorizontalAlignment.Left, VerticalAlignment.Bottom, new Thickness(0), Cursors.SizeNESW);
            AddSingleResizeThumb(ResizeEdgeFlags.Bottom | ResizeEdgeFlags.Right, 14, 14, HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0), Cursors.SizeNWSE);
        }

        private void AddSingleResizeThumb(
            ResizeEdgeFlags edges,
            double width,
            double height,
            HorizontalAlignment hAlign,
            VerticalAlignment vAlign,
            Thickness margin,
            Cursor cursor)
        {
            Thumb thumb = new Thumb
            {
                Tag = edges,
                HorizontalAlignment = hAlign,
                VerticalAlignment = vAlign,
                Margin = margin,
                Cursor = cursor,
                Background = Brushes.Transparent,
                Template = InvisibleThumbTemplate,
                Focusable = false,
                IsTabStop = false,
                FocusVisualStyle = null
            };
            if (!double.IsNaN(width))
            {
                thumb.Width = width;
            }
            if (!double.IsNaN(height))
            {
                thumb.Height = height;
            }

            thumb.DragStarted += Resize_DragStarted;
            thumb.DragDelta += Resize_DragDelta;
            thumb.DragCompleted += Resize_DragCompleted;
            Panel.SetZIndex(thumb, 100);
            _shellGrid.Children.Add(thumb);
            _resizeThumbs.Add(thumb);
        }

        private void UpdateDockChrome()
        {
            if (_header == null ||
                _collapseGlyph == null ||
                _rootGrid == null ||
                _headerGrid == null)
            {
                return;
            }

            string edge = GetTitleSide() ?? RegionConfig.DockNone;
            bool vertical = IsVerticalDock();
            bool bottom =
                string.Equals(edge, RegionConfig.DockBottom, StringComparison.Ordinal);
            bool right =
                string.Equals(edge, RegionConfig.DockRight, StringComparison.Ordinal);
            bool verticalCollapsed = _collapsed && vertical;

            ConfigureDockStructure(vertical, bottom, right, verticalCollapsed);
            ConfigureHeaderGridLayout(vertical);
            // 竖排收起后也要留着标题，否则一排竖条长得一模一样，分不清哪个是哪个
            RefreshTitleText();
            _titleText.Visibility = _renameBox == null
                ? Visibility.Visible
                : Visibility.Collapsed;
            _launchButton.Visibility = !verticalCollapsed && _model.HasValidLaunchItems()
                ? Visibility.Visible
                : Visibility.Collapsed;
            UpdateCollapsedTitleMaxWidth();

            Visibility resizeVisibility = _collapsed ? Visibility.Collapsed : Visibility.Visible;
            for (int i = 0; i < _resizeThumbs.Count; i++)
            {
                _resizeThumbs[i].Visibility = resizeVisibility;
            }

            _header.Padding = vertical
                ? new Thickness(0, 6, 0, 4)
                : new Thickness(9, 0, 9, 0);

            _headerGrid.LayoutTransform = Transform.Identity;
            _launchButton.RenderTransform = Transform.Identity;
            _collapseButton.RenderTransform = Transform.Identity;

            if (!_collapsed)
            {
                if (string.Equals(edge, RegionConfig.DockTop, StringComparison.Ordinal))
                {
                    _collapseGlyph.Text = "▴";
                }
                else if (string.Equals(edge, RegionConfig.DockBottom, StringComparison.Ordinal))
                {
                    _collapseGlyph.Text = "▾";
                }
                else if (string.Equals(edge, RegionConfig.DockLeft, StringComparison.Ordinal))
                {
                    _collapseGlyph.Text = "◂";
                }
                else if (string.Equals(edge, RegionConfig.DockRight, StringComparison.Ordinal))
                {
                    _collapseGlyph.Text = "▸";
                }
                else
                {
                    _collapseGlyph.Text = "▾";
                }
            }
            else
            {
                if (string.Equals(edge, RegionConfig.DockTop, StringComparison.Ordinal))
                {
                    _collapseGlyph.Text = "▾";
                }
                else if (string.Equals(edge, RegionConfig.DockBottom, StringComparison.Ordinal))
                {
                    _collapseGlyph.Text = "▴";
                }
                else if (string.Equals(edge, RegionConfig.DockLeft, StringComparison.Ordinal))
                {
                    _collapseGlyph.Text = "▸";
                }
                else if (string.Equals(edge, RegionConfig.DockRight, StringComparison.Ordinal))
                {
                    _collapseGlyph.Text = "◂";
                }
                else
                {
                    _collapseGlyph.Text = "▸";
                }
            }
        }

        private void ConfigureHeaderGridLayout(bool vertical)
        {
            _headerGrid.RowDefinitions.Clear();
            _headerGrid.ColumnDefinitions.Clear();

            if (vertical)
            {
                _headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                _headerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                _headerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                _headerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                _headerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                PlaceGridChild(_titleText, 0, 0, 1, 1);
                _titleText.TextAlignment = TextAlignment.Center;
                _titleText.HorizontalAlignment = HorizontalAlignment.Center;
                _titleText.VerticalAlignment = VerticalAlignment.Top;
                _titleText.MinWidth = 0;
                _titleText.MaxWidth = 30;
                _titleText.Padding = new Thickness(0, 2, 0, 4);
                _titleText.LineHeight = 16.0;
                _titleText.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                _titleText.TextWrapping = TextWrapping.NoWrap;
                _titleText.TextTrimming = TextTrimming.CharacterEllipsis;

                PlaceGridChild(_headerDragArea, 1, 0, 1, 1);

                PlaceGridChild(_launchButton, 2, 0, 1, 1);
                _launchButton.HorizontalAlignment = HorizontalAlignment.Center;
                _launchButton.Margin = new Thickness(0, 2, 0, 2);

                PlaceGridChild(_collapseButton, 3, 0, 1, 1);
                _collapseButton.HorizontalAlignment = HorizontalAlignment.Center;
                _collapseButton.Margin = new Thickness(0, 2, 0, 2);
                return;
            }

            _headerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            PlaceGridChild(_titleText, 0, 0, 1, 1);
            _titleText.TextAlignment = TextAlignment.Left;
            _titleText.HorizontalAlignment = HorizontalAlignment.Left;
            _titleText.VerticalAlignment = VerticalAlignment.Center;
            _titleText.MinWidth = 72;
            _titleText.MaxWidth = 260;
            _titleText.MaxHeight = double.PositiveInfinity;
            _titleText.Padding = new Thickness(0, 0, 10, 0);
            _titleText.LineHeight = double.NaN;
            _titleText.LineStackingStrategy = LineStackingStrategy.MaxHeight;
            _titleText.TextWrapping = TextWrapping.NoWrap;
            _titleText.TextTrimming = TextTrimming.CharacterEllipsis;

            PlaceGridChild(_headerDragArea, 0, 1, 1, 1);

            PlaceGridChild(_launchButton, 0, 2, 1, 1);
            _launchButton.HorizontalAlignment = HorizontalAlignment.Center;
            _launchButton.Margin = new Thickness(5, 0, 2, 0);

            PlaceGridChild(_collapseButton, 0, 3, 1, 1);
            _collapseButton.HorizontalAlignment = HorizontalAlignment.Center;
            _collapseButton.Margin = new Thickness(2, 0, 2, 0);
        }

        /// <summary>
        /// 更新竖排标题的 MaxHeight（横排恢复 MaxWidth=260）：构造阶段 ActualHeight 为 0 时回退使用 Height/_expandedHeight，
        /// 并在 SizeChanged 时再次同步，避免长标题撑出分区。
        /// </summary>
        private void UpdateCollapsedTitleMaxWidth()
        {
            if (_titleText == null)
            {
                return;
            }

            if (!IsVerticalDock())
            {
                _titleText.MaxWidth = 260.0;
                _titleText.MaxHeight = double.PositiveInfinity;
                return;
            }

            double hostHeight = ActualHeight > 1.0
                ? ActualHeight
                : (!double.IsNaN(Height) && Height > 1.0 ? Height : _expandedHeight);
            double launchReserve = (_launchButton != null && _launchButton.Visibility == Visibility.Visible) ? 30.0 : 0.0;
            double reserved = _contentPadding.Top + _contentPadding.Bottom + 14.0 + 30.0 + launchReserve;
            _titleText.MaxWidth = 30.0;
            _titleText.MaxHeight = Math.Max(32.0, hostHeight - reserved);
        }

        private void ConfigureDockStructure(
            bool vertical,
            bool bottom,
            bool right,
            bool verticalCollapsed)
        {
            _contentPadding = vertical
                ? new Thickness(4)
                : new Thickness(7);
            if (_rootGrid != null)
            {
                _rootGrid.Margin = _contentPadding;
            }
            _itemsScroll.Visibility = _collapsed
                ? Visibility.Collapsed
                : Visibility.Visible;

            if (vertical)
            {
                _headerRow = _firstRow;
                _contentRow = _firstRow;
                _firstRow.Height = new GridLength(1, GridUnitType.Star);
                _secondRow.Height = new GridLength(0);

                _headerColumn = right ? _secondColumn : _firstColumn;
                _contentColumn = right ? _firstColumn : _secondColumn;
                _headerColumn.Width = new GridLength(32);
                _contentColumn.Width = verticalCollapsed
                    ? new GridLength(0)
                    : new GridLength(1, GridUnitType.Star);

                Grid.SetRow(_header, 0);
                Grid.SetRowSpan(_header, 2);
                Grid.SetColumn(_header, right ? 1 : 0);
                Grid.SetColumnSpan(_header, 1);
                _header.Width = double.NaN;
                _header.Height = double.NaN;
                _header.Margin = right
                    ? new Thickness(6, 0, 0, 0)
                    : new Thickness(0, 0, 6, 0);

                PlaceGridChild(_itemsScroll, 0, right ? 0 : 1, 2, 1);
                return;
            }

            _headerColumn = _firstColumn;
            _contentColumn = _secondColumn;
            _firstColumn.Width = new GridLength(1, GridUnitType.Star);
            _secondColumn.Width = new GridLength(0);
            _headerRow = bottom ? _secondRow : _firstRow;
            _contentRow = bottom ? _firstRow : _secondRow;
            _headerRow.Height = GridLength.Auto;
            _contentRow.Height = _collapsed
                ? new GridLength(0)
                : new GridLength(1, GridUnitType.Star);

            Grid.SetRow(_header, bottom ? 1 : 0);
            Grid.SetRowSpan(_header, 1);
            Grid.SetColumn(_header, 0);
            Grid.SetColumnSpan(_header, 2);
            _header.Width = double.NaN;
            _header.Height = 34.0;
            _header.Margin = bottom
                ? new Thickness(0, 6, 0, 0)
                : new Thickness(0, 0, 0, 6);

            PlaceGridChild(_itemsScroll, bottom ? 0 : 1, 0, 1, 2);
        }

        private static void PlaceGridChild(
            UIElement child,
            int row,
            int column,
            int rowSpan,
            int columnSpan)
        {
            if (child == null)
            {
                return;
            }

            Grid.SetRow(child, row);
            Grid.SetRowSpan(child, rowSpan);
            Grid.SetColumn(child, column);
            Grid.SetColumnSpan(child, columnSpan);
        }

        private static void SetCounterRotation(FrameworkElement element, double angle)
        {
            if (element == null)
            {
                return;
            }

            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.RenderTransform = Math.Abs(angle) < 0.01
                ? Transform.Identity
                : new RotateTransform(angle);
        }

        private void NotifyLayoutChanged()
        {
            if (_layoutChangedCallback != null)
            {
                _layoutChangedCallback(this);
            }
        }

        /// <summary>开始轮询光标：自动展开后靠它判断是否真的离开分区。</summary>
        private void StartCollapseWatch()
        {
            if (_collapseWatch == null)
            {
                _collapseWatch = new DispatcherTimer();
                _collapseWatch.Interval = TimeSpan.FromMilliseconds(150);
                _collapseWatch.Tick += CollapseWatch_Tick;
            }

            _outsideTicks = 0;
            _collapseWatch.Start();
        }

        private void StopCollapseWatch()
        {
            _outsideTicks = 0;
            if (_collapseWatch != null)
            {
                _collapseWatch.Stop();
            }
        }

        private void CollapseWatch_Tick(object sender, EventArgs e)
        {
            if (!_autoExpanded)
            {
                StopCollapseWatch();
                return;
            }

            // 抽屉/菜单/拖动/弹窗期间只是暂停判断，不停止轮询
            if (_pinnedExpanded ||
                _interactionActive ||
                _modalDialogDepth > 0 ||
                HasOpenContextMenu ||
                _moving ||
                IsResizing)
            {
                _outsideTicks = 0;
                return;
            }

            if ((DateTime.UtcNow - _lastAutoExpandUtc).TotalMilliseconds < 300.0)
            {
                _outsideTicks = 0;
                return;
            }

            if (IsCursorInsideRegion())
            {
                _outsideTicks = 0;
                return;
            }

            _outsideTicks++;
            if (_outsideTicks >= 2)
            {
                StopCollapseWatch();
                CollapseTemporary();
            }
        }

        /// <summary>用真实光标屏幕坐标判断是否在分区内，不依赖 WPF 的鼠标事件。</summary>
        private bool IsCursorInsideRegion()
        {
            try
            {
                System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
                Point topLeft = PointToScreen(new Point(0, 0));
                Point bottomRight = PointToScreen(new Point(ActualWidth, ActualHeight));
                return cursor.X >= topLeft.X &&
                    cursor.Y >= topLeft.Y &&
                    cursor.X <= bottomRight.X &&
                    cursor.Y <= bottomRight.Y;
            }
            catch
            {
                return IsMouseOver;
            }
        }

        /// <summary>诊断用：GHOSTDESK_DEBUG_COLLAPSE=1 时把收起原因写进临时日志。</summary>
        private void LogCollapse(string reason)
        {
            try
            {
                if (!string.Equals(
                    Environment.GetEnvironmentVariable("GHOSTDESK_DEBUG_COLLAPSE"),
                    "1",
                    StringComparison.Ordinal))
                {
                    return;
                }

                string path = System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(),
                    "ghostdesk-collapse.log");
                System.IO.File.AppendAllText(
                    path,
                    DateTime.Now.ToString("HH:mm:ss.fff") + "  " + _model.Name + "  " + reason +
                    "  cursor=" + System.Windows.Forms.Cursor.Position.X + "," +
                    System.Windows.Forms.Cursor.Position.Y + Environment.NewLine);
            }
            catch
            {
            }
        }

        private void CollapseTemporary()
        {
            LogCollapse("auto-collapse");
            _autoExpanded = false;
            _pinnedExpanded = false;
            SetCollapsed(true);
        }

        private void LaunchButton_Click(object sender, RoutedEventArgs e)
        {
            DesktopWindow owner = Window.GetWindow(this) as DesktopWindow;
            if (owner != null)
            {
                owner.RequestLaunch(_model.Id);
            }
        }

        private void LaunchButton_MouseEnter(object sender, MouseEventArgs e)
        {
            SetInteraction(true);
        }

        private void LaunchButton_MouseLeave(object sender, MouseEventArgs e)
        {
            SetInteraction(false);
        }

        public void AddItemToLaunch(DesktopItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.Path))
            {
                return;
            }

            if (_model.LaunchItems == null)
            {
                _model.LaunchItems = new List<DesktopItem>();
            }

            foreach (DesktopItem existing in _model.LaunchItems)
            {
                if (existing != null &&
                    string.Equals(existing.Path, item.Path, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            _model.LaunchItems.Add(CloneItem(item));
            RefreshLaunchButton();
            NotifyChanged();
        }

        public void RefreshLaunchButton()
        {
            if (_launchButton == null)
            {
                return;
            }

            int count = _model.GetValidLaunchItemCount();
            bool verticalCollapsed = _collapsed && IsVerticalDock();
            _launchButton.Visibility = !verticalCollapsed && count > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            _launchButton.ToolTip = count > 0 ? "一键启动（" + count + " 项）" : "一键启动";
        }

        private static DesktopItem CloneItem(DesktopItem item)
        {
            if (item == null)
            {
                return null;
            }

            return new DesktopItem
            {
                Type = item.Type,
                Path = item.Path,
                OriginalPath = item.OriginalPath,
                Name = item.Name,
                Aliases = item.Aliases,
                IconPath = item.IconPath
            };
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            if (_removeCallback != null)
            {
                _removeCallback(this);
            }
        }

        private void Region_DragOver(object sender, DragEventArgs e)
        {
            ItemDragPayload payload = e.Data.GetData(ItemDragFormat) as ItemDragPayload;
            if (payload != null && payload.Item != null)
            {
                e.Effects = DragDropEffects.Move;
                if (payload.Source == this)
                {
                    PreviewReorder(e.GetPosition(_itemsHost), payload.Control);
                }

                e.Handled = true;
                return;
            }

            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
            }
        }

        private void Region_Drop(object sender, DragEventArgs e)
        {
            ItemDragPayload payload = e.Data.GetData(ItemDragFormat) as ItemDragPayload;
            if (payload != null && payload.Item != null)
            {
                payload.Dropped = true;
                if (payload.Source == this)
                {
                    if (_internalDragActive)
                    {
                        CompleteInternalDrag(GetCursorScreenPoint());
                    }
                    else
                    {
                        PreviewReorder(GetInternalDragHitPoint(GetCursorScreenPoint()), payload.Control);
                        CommitVisualOrder(_dragPreviewOrder);
                    }
                }
                else if (payload.Source != null)
                {
                    if (AddTransferredItem(payload.Item))
                    {
                        payload.Source.RemoveItemForRegionMove(payload.Item);
                    }
                }

                e.Effects = DragDropEffects.Move;
                e.Handled = true;
                return;
            }

            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                return;
            }

            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null)
            {
                return;
            }

            foreach (string file in files)
            {
                AddPath(file);
            }
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        }

        private void QueueReorderPreview(Point point)
        {
            if (!_internalDragActive || _internalDragItem == null)
            {
                return;
            }

            _pendingReorder = point;
            EnsureReorderFrame();
        }

        private void EnsureReorderFrame()
        {
            if (_reorderFrameQueued)
            {
                return;
            }

            _reorderFrameQueued = true;
            CompositionTarget.Rendering += ReorderRendering;
        }

        private void ReorderRendering(object sender, EventArgs e)
        {
            RenderingEventArgs frame = e as RenderingEventArgs;
            if (frame != null)
            {
                if (_lastReorderRenderingTime == frame.RenderingTime)
                {
                    return;
                }

                _lastReorderRenderingTime = frame.RenderingTime;
            }

            AdvanceIconMotions();

            if (_internalDragActive && !_oleTransferRunning)
            {
                TryAutoScrollDuringDrag();
            }

            if (_internalDragActive && _pendingReorder.HasValue)
            {
                Point point = _pendingReorder.Value;
                _pendingReorder = null;
                PreviewReorder(point, _internalDragItem);
            }

            if (!_internalDragActive && !HasActiveIconMotions())
            {
                CancelReorderFrame();
            }
        }

        private void TryAutoScrollDuringDrag()
        {
            if (_itemsScroll == null || _itemsScroll.ScrollableHeight <= 0.5)
            {
                return;
            }

            Point cursor = GetCursorScreenPoint();
            Point scrollPoint;
            try
            {
                scrollPoint = _itemsScroll.PointFromScreen(cursor);
            }
            catch
            {
                return;
            }

            double viewportWidth = _itemsScroll.ViewportWidth;
            double viewportHeight = _itemsScroll.ViewportHeight;
            if (viewportWidth <= 0 || viewportHeight <= 0)
            {
                return;
            }

            if (scrollPoint.X < -InternalDragExitMargin ||
                scrollPoint.X > viewportWidth + InternalDragExitMargin)
            {
                return;
            }

            const double edgeZone = 28.0;
            double delta = 0.0;
            if (scrollPoint.Y >= -InternalDragExitMargin && scrollPoint.Y < edgeZone)
            {
                double ratio = Math.Min(1.0, (edgeZone - scrollPoint.Y) / (edgeZone + InternalDragExitMargin));
                delta = -(2.0 + 5.5 * ratio);
            }
            else if (scrollPoint.Y > viewportHeight - edgeZone &&
                scrollPoint.Y <= viewportHeight + InternalDragExitMargin)
            {
                double ratio = Math.Min(1.0,
                    (scrollPoint.Y - (viewportHeight - edgeZone)) / (edgeZone + InternalDragExitMargin));
                delta = 2.0 + 5.5 * ratio;
            }

            if (Math.Abs(delta) < 0.1)
            {
                return;
            }

            double nextOffset = Math.Max(0.0,
                Math.Min(_itemsScroll.ScrollableHeight, _itemsScroll.VerticalOffset + delta));
            if (Math.Abs(nextOffset - _itemsScroll.VerticalOffset) >= 0.2)
            {
                _itemsScroll.ScrollToVerticalOffset(nextOffset);
                _pendingReorder = GetInternalDragHitPoint(cursor);
            }
        }

        private void CancelReorderFrame()
        {
            if (_reorderFrameQueued)
            {
                CompositionTarget.Rendering -= ReorderRendering;
            }

            _reorderFrameQueued = false;
            _pendingReorder = null;
            _lastReorderRenderingTime = null;
        }

        private void PreviewReorder(Point point, DesktopItemControl dragged)
        {
            if (dragged == null || !_itemsHost.Children.Contains(dragged))
            {
                return;
            }

            if (_dragSlotRects == null || _dragSlotRects.Count != _itemsHost.Children.Count)
            {
                _dragSlotRects = CaptureDragSlotRects();
            }

            DesktopItemControl mergeTarget = FindMergeTargetControl(point, dragged);
            if (mergeTarget != null)
            {
                SetMergeTargetControl(mergeTarget);
                return;
            }

            SetMergeTargetControl(null);

            if (IsFreeDragModeFor(dragged) || _pinDropArmed)
            {
                return;
            }

            EnsureAutoFlowDragState();
            if (_dragPreviewOrder == null || _dragAutoFlowSlotRects == null)
            {
                return;
            }

            int currentIndex = _dragPreviewOrder.IndexOf(dragged);
            if (currentIndex < 0 || _dragPreviewOrder.Count != _dragAutoFlowSlotRects.Count)
            {
                return;
            }

            bool draggedIsGroup = dragged.Model != null && dragged.Model.IsGroup;
            bool[] occupied = new bool[_dragPreviewOrder.Count];
            for (int i = 0; i < _dragPreviewOrder.Count; i++)
            {
                occupied[i] = !ReferenceEquals(_dragPreviewOrder[i], dragged);
            }

            DragSlotDecision decision = FindDragSlotAction(
                _dragAutoFlowSlotRects,
                occupied,
                point,
                currentIndex,
                draggedIsGroup);

            if (decision.Action == DragSlotActionKind.Merge &&
                decision.TargetSlot >= 0 &&
                decision.TargetSlot < _dragPreviewOrder.Count)
            {
                DesktopItemControl targetControl = _dragPreviewOrder[decision.TargetSlot];
                if (targetControl != null && !ReferenceEquals(targetControl, dragged))
                {
                    SetMergeTargetControl(targetControl);
                    return;
                }
            }

            int targetIndex = decision.TargetSlot;
            if (targetIndex < 0)
            {
                targetIndex = 0;
            }
            if (targetIndex >= _dragPreviewOrder.Count)
            {
                targetIndex = _dragPreviewOrder.Count - 1;
            }
            if (targetIndex == currentIndex)
            {
                return;
            }

            List<DesktopItemControl> nextOrder = new List<DesktopItemControl>(_dragPreviewOrder);
            nextOrder.Remove(dragged);
            if (targetIndex > nextOrder.Count)
            {
                targetIndex = nextOrder.Count;
            }
            nextOrder.Insert(targetIndex, dragged);
            _dragPreviewOrder = nextOrder;

            for (int previewIndex = 0; previewIndex < nextOrder.Count; previewIndex++)
            {
                DesktopItemControl item = nextOrder[previewIndex];
                int anchorIndex = _dragAutoFlowControls.IndexOf(item);
                if (anchorIndex < 0 ||
                    anchorIndex >= _dragAutoFlowSlotRects.Count ||
                    previewIndex >= _dragAutoFlowSlotRects.Count)
                {
                    continue;
                }

                double dx = _dragAutoFlowSlotRects[previewIndex].X - _dragAutoFlowSlotRects[anchorIndex].X;
                double dy = _dragAutoFlowSlotRects[previewIndex].Y - _dragAutoFlowSlotRects[anchorIndex].Y;
                double duration = ReferenceEquals(item, dragged)
                    ? PlaceholderGlideDurationMs
                    : ReorderSlideDurationMs;
                MoveIconToOffset(item, dx, dy, duration);
            }
        }

        private DesktopItemControl FindMergeTargetControl(Point point, DesktopItemControl dragged)
        {
            if (dragged == null ||
                (dragged.Model != null && dragged.Model.IsGroup) ||
                _itemsHost == null ||
                _dragSlotRects == null ||
                _dragSlotRects.Count != _itemsHost.Children.Count)
            {
                return null;
            }

            bool hasLiveAutoFlow = !IsFreeDragModeFor(dragged) &&
                !_pinDropArmed &&
                _dragPreviewOrder != null &&
                _dragAutoFlowSlotRects != null &&
                _dragPreviewOrder.Count == _dragAutoFlowSlotRects.Count;

            if (hasLiveAutoFlow)
            {
                int liveHit = FindMergeCoreHitIndex(_dragAutoFlowSlotRects, _dragPreviewOrder, point, dragged);
                if (liveHit >= 0)
                {
                    return _dragPreviewOrder[liveHit];
                }

                for (int i = 0; i < _itemsHost.Children.Count; i++)
                {
                    DesktopItemControl candidate = _itemsHost.Children[i] as DesktopItemControl;
                    if (candidate == null ||
                        ReferenceEquals(candidate, dragged) ||
                        candidate.Model == null ||
                        !candidate.Model.HasCustomPosition)
                    {
                        continue;
                    }

                    if (IsInsideMergeCore(_dragSlotRects[i], point))
                    {
                        return candidate;
                    }
                }

                return null;
            }

            for (int i = 0; i < _itemsHost.Children.Count; i++)
            {
                DesktopItemControl candidate = _itemsHost.Children[i] as DesktopItemControl;
                if (candidate == null || ReferenceEquals(candidate, dragged))
                {
                    continue;
                }

                if (IsInsideMergeCore(_dragSlotRects[i], point))
                {
                    return candidate;
                }
            }

            return null;
        }

        internal static bool IsInsideMergeCore(Rect slot, Point point)
        {
            double insetX = Math.Min(MergeTargetInset, Math.Max(4.0, (slot.Width - 24.0) * 0.5));
            double insetY = Math.Min(MergeTargetInset, Math.Max(4.0, (slot.Height - 24.0) * 0.5));
            Rect mergeCore = new Rect(
                slot.X + insetX,
                slot.Y + insetY,
                Math.Max(24.0, slot.Width - insetX * 2.0),
                Math.Max(24.0, slot.Height - insetY * 2.0));
            return mergeCore.Contains(point);
        }

        internal static int FindMergeCoreHitIndex(
            IList<Rect> slots,
            IList<DesktopItemControl> controls,
            Point point,
            DesktopItemControl dragged)
        {
            if (slots == null || controls == null)
            {
                return -1;
            }

            int count = Math.Min(slots.Count, controls.Count);
            for (int i = 0; i < count; i++)
            {
                DesktopItemControl candidate = controls[i];
                if (candidate == null || ReferenceEquals(candidate, dragged))
                {
                    continue;
                }

                if (IsInsideMergeCore(slots[i], point))
                {
                    return i;
                }
            }

            return -1;
        }

        private void EnsureAutoFlowDragState()
        {
            if (_dragAutoFlowControls != null &&
                _dragAutoFlowSlotRects != null &&
                _dragPreviewOrder != null)
            {
                return;
            }

            if (_dragSlotRects == null || _dragSlotRects.Count != _itemsHost.Children.Count)
            {
                _dragSlotRects = CaptureDragSlotRects();
            }

            _dragAutoFlowControls = new List<DesktopItemControl>(_itemsHost.Children.Count);
            _dragAutoFlowSlotRects = new List<Rect>(_itemsHost.Children.Count);
            for (int i = 0; i < _itemsHost.Children.Count; i++)
            {
                DesktopItemControl item = _itemsHost.Children[i] as DesktopItemControl;
                if (item == null || (item.Model != null && item.Model.HasCustomPosition))
                {
                    continue;
                }

                _dragAutoFlowControls.Add(item);
                if (i < _dragSlotRects.Count)
                {
                    _dragAutoFlowSlotRects.Add(_dragSlotRects[i]);
                }
            }

            _dragPreviewOrder = new List<DesktopItemControl>(_dragAutoFlowControls);
        }

        private bool IsFreeDragModeFor(DesktopItemControl dragged)
        {
            if (_model != null && _model.IsFreeLayout)
            {
                return true;
            }

            return dragged != null &&
                dragged.Model != null &&
                dragged.Model.HasCustomPosition;
        }

        private List<Rect> CaptureDragSlotRects()
        {
            List<Rect> rects = new List<Rect>(_itemsHost.Children.Count);
            foreach (UIElement child in _itemsHost.Children)
            {
                DesktopItemControl item = child as DesktopItemControl;
                if (item == null)
                {
                    continue;
                }

                Point point = item.TranslatePoint(new Point(0, 0), _itemsHost);
                TranslateTransform transform = item.RenderTransform as TranslateTransform;
                if (transform != null)
                {
                    point.X -= transform.X;
                    point.Y -= transform.Y;
                }

                double width = item.RenderSize.Width > 0 ? item.RenderSize.Width : 82.0;
                double height = item.RenderSize.Height > 0 ? item.RenderSize.Height : 94.0;
                rects.Add(new Rect(point.X, point.Y, width, height));
            }

            return rects;
        }

        private Point GetInternalDragHitPoint(Point screenPoint)
        {
            Point hostPoint = PointToItemsHost(screenPoint);
            if (_internalDragItem == null)
            {
                return hostPoint;
            }

            double width = _internalDragItem.ActualWidth > 0 ? _internalDragItem.ActualWidth : 82.0;
            double height = _internalDragItem.ActualHeight > 0 ? _internalDragItem.ActualHeight : 94.0;
            return new Point(
                hostPoint.X - _internalDragGrabOffset.X + width * 0.5,
                hostPoint.Y - _internalDragGrabOffset.Y + height * 0.5);
        }

        private void MoveIconToOffset(DesktopItemControl item, double x, double y)
        {
            MoveIconToOffset(item, x, y, ReorderSlideDurationMs);
        }

        private void MoveIconToOffset(DesktopItemControl item, double x, double y, double durationMs)
        {
            TranslateTransform transform = item.RenderTransform as TranslateTransform;
            if (transform == null)
            {
                if (Math.Abs(x) < 0.1 && Math.Abs(y) < 0.1)
                {
                    return;
                }

                transform = new TranslateTransform();
                item.RenderTransform = transform;
            }

            Point target = new Point(x, y);
            Point existing;
            if (_itemTargetOffsets.TryGetValue(item, out existing) &&
                Math.Abs(existing.X - target.X) < 0.1 &&
                Math.Abs(existing.Y - target.Y) < 0.1)
            {
                return;
            }

            transform.BeginAnimation(TranslateTransform.XProperty, null);
            transform.BeginAnimation(TranslateTransform.YProperty, null);

            IconOffsetMotion state;
            if (!_itemOffsetMotions.TryGetValue(item, out state) ||
                !ReferenceEquals(state.Transform, transform))
            {
                state = new IconOffsetMotion(transform);
                _itemOffsetMotions[item] = state;
            }

            state.Start = new Point(transform.X, transform.Y);
            state.Target = target;
            state.Started = Stopwatch.GetTimestamp();
            state.DurationMs = durationMs > 1.0 ? durationMs : ReorderSlideDurationMs;
            state.Active = true;
            _itemTargetOffsets[item] = target;
            EnsureReorderFrame();
        }

        private void SetItemMotionOffsetImmediate(DesktopItemControl item, double x, double y)
        {
            if (item == null)
            {
                return;
            }

            TranslateTransform transform = item.RenderTransform as TranslateTransform;
            if (transform == null)
            {
                transform = new TranslateTransform();
                item.RenderTransform = transform;
            }

            transform.BeginAnimation(TranslateTransform.XProperty, null);
            transform.BeginAnimation(TranslateTransform.YProperty, null);
            transform.X = x;
            transform.Y = y;
            _itemTargetOffsets[item] = new Point(x, y);
        }

        private void AdvanceIconMotions()
        {
            long now = Stopwatch.GetTimestamp();
            foreach (IconOffsetMotion state in _itemOffsetMotions.Values)
            {
                if (!state.Active)
                {
                    continue;
                }

                long elapsedTicks = (now - state.Started) * TimeSpan.TicksPerSecond /
                    Stopwatch.Frequency;
                double milliseconds = TimeSpan.FromTicks(elapsedTicks).TotalMilliseconds;
                double duration = state.DurationMs > 1.0 ? state.DurationMs : ReorderSlideDurationMs;
                double progress = Math.Min(1.0, milliseconds / duration);
                double remaining = 1.0 - progress;
                double eased = 1.0 - remaining * remaining * remaining;
                state.Transform.X = state.Start.X + (state.Target.X - state.Start.X) * eased;
                state.Transform.Y = state.Start.Y + (state.Target.Y - state.Start.Y) * eased;
                if (progress == 1.0)
                {
                    state.Active = false;
                    state.Transform.X = state.Target.X;
                    state.Transform.Y = state.Target.Y;
                }
            }
        }

        private bool HasActiveIconMotions()
        {
            foreach (IconOffsetMotion state in _itemOffsetMotions.Values)
            {
                if (state.Active)
                {
                    return true;
                }
            }

            return false;
        }

        internal static int FindDragSlotIndex(IList<Rect> slots, Point hitPoint, int currentSlot)
        {
            if (slots == null || slots.Count == 0)
            {
                return 0;
            }

            if (currentSlot >= 0 && currentSlot < slots.Count)
            {
                Rect current = slots[currentSlot];
                if (hitPoint.X >= current.Left - ReorderHysteresis &&
                    hitPoint.X <= current.Right + ReorderHysteresis &&
                    hitPoint.Y >= current.Top - ReorderHysteresis &&
                    hitPoint.Y <= current.Bottom + ReorderHysteresis)
                {
                    return currentSlot;
                }
            }

            for (int index = 0; index < slots.Count; index++)
            {
                if (slots[index].Contains(hitPoint))
                {
                    return index;
                }
            }

            List<int> rowStarts = new List<int>();
            List<int> rowEnds = new List<int>();
            List<double> rowTops = new List<double>();
            List<double> rowBottoms = new List<double>();
            List<double> rowCenters = new List<double>();

            for (int index = 0; index < slots.Count; index++)
            {
                Rect slot = slots[index];
                double slotCenterY = slot.Top + slot.Height * 0.5;
                if (rowStarts.Count == 0)
                {
                    rowStarts.Add(index);
                    rowEnds.Add(index);
                    rowTops.Add(slot.Top);
                    rowBottoms.Add(slot.Bottom);
                    rowCenters.Add(slotCenterY);
                    continue;
                }

                int rowIdx = rowStarts.Count - 1;
                double tolerance = Math.Max(16.0, slot.Height * 0.5);
                if (Math.Abs(slotCenterY - rowCenters[rowIdx]) <= tolerance)
                {
                    rowEnds[rowIdx] = index;
                    if (slot.Top < rowTops[rowIdx])
                    {
                        rowTops[rowIdx] = slot.Top;
                    }
                    if (slot.Bottom > rowBottoms[rowIdx])
                    {
                        rowBottoms[rowIdx] = slot.Bottom;
                    }
                }
                else
                {
                    rowStarts.Add(index);
                    rowEnds.Add(index);
                    rowTops.Add(slot.Top);
                    rowBottoms.Add(slot.Bottom);
                    rowCenters.Add(slotCenterY);
                }
            }

            int targetRow = -1;
            if (hitPoint.Y < rowTops[0])
            {
                targetRow = 0;
            }
            else if (hitPoint.Y > rowBottoms[rowBottoms.Count - 1])
            {
                return slots.Count - 1;
            }
            else
            {
                double bestRowDistance = double.MaxValue;
                for (int r = 0; r < rowStarts.Count; r++)
                {
                    if (hitPoint.Y >= rowTops[r] - 4.0 && hitPoint.Y <= rowBottoms[r] + 4.0)
                    {
                        targetRow = r;
                        break;
                    }

                    double dist = Math.Abs(hitPoint.Y - rowCenters[r]);
                    if (dist < bestRowDistance)
                    {
                        bestRowDistance = dist;
                        targetRow = r;
                    }
                }
            }

            if (targetRow < 0)
            {
                targetRow = 0;
            }

            int start = rowStarts[targetRow];
            int end = rowEnds[targetRow];
            if (hitPoint.X <= slots[start].Left)
            {
                return start;
            }
            if (hitPoint.X >= slots[end].Right)
            {
                return end;
            }

            int bestSlot = start;
            double bestXDist = double.MaxValue;
            for (int index = start; index <= end; index++)
            {
                double centerX = slots[index].Left + slots[index].Width * 0.5;
                double dist = Math.Abs(hitPoint.X - centerX);
                if (dist < bestXDist)
                {
                    bestXDist = dist;
                    bestSlot = index;
                }
            }

            return bestSlot;
        }

        internal static DragSlotDecision FindDragSlotAction(
            IList<Rect> slots,
            IList<bool> slotOccupiedByOther,
            Point hitPoint,
            int currentSlot,
            bool draggedIsGroup)
        {
            DragSlotDecision decision = new DragSlotDecision
            {
                Action = DragSlotActionKind.Reorder,
                TargetSlot = FindDragSlotIndex(slots, hitPoint, currentSlot)
            };

            if (draggedIsGroup || slots == null || slots.Count == 0 || slotOccupiedByOther == null)
            {
                return decision;
            }

            int count = Math.Min(slots.Count, slotOccupiedByOther.Count);
            for (int i = 0; i < count; i++)
            {
                if (i == currentSlot || !slotOccupiedByOther[i])
                {
                    continue;
                }

                Rect slot = slots[i];
                double insetX = Math.Min(MergeTargetInset, Math.Max(4.0, (slot.Width - 24.0) * 0.5));
                double insetY = Math.Min(MergeTargetInset, Math.Max(4.0, (slot.Height - 24.0) * 0.5));
                Rect mergeCore = new Rect(
                    slot.X + insetX,
                    slot.Y + insetY,
                    Math.Max(24.0, slot.Width - insetX * 2.0),
                    Math.Max(24.0, slot.Height - insetY * 2.0));
                if (mergeCore.Contains(hitPoint))
                {
                    decision.Action = DragSlotActionKind.Merge;
                    decision.TargetSlot = i;
                    return decision;
                }
            }

            if (decision.TargetSlot != currentSlot &&
                currentSlot >= 0 &&
                currentSlot < count &&
                decision.TargetSlot >= 0 &&
                decision.TargetSlot < count &&
                slotOccupiedByOther[decision.TargetSlot])
            {
                Rect curRect = slots[currentSlot];
                Rect candRect = slots[decision.TargetSlot];
                double curCenterX = curRect.X + curRect.Width * 0.5;
                double curCenterY = curRect.Y + curRect.Height * 0.5;
                double insetX = Math.Min(MergeTargetInset, Math.Max(4.0, (candRect.Width - 24.0) * 0.5));
                double insetY = Math.Min(MergeTargetInset, Math.Max(4.0, (candRect.Height - 24.0) * 0.5));

                if (hitPoint.Y >= candRect.Top && hitPoint.Y <= candRect.Bottom)
                {
                    if ((curCenterX < candRect.Left && hitPoint.X < candRect.Left + insetX) ||
                        (curCenterX > candRect.Right && hitPoint.X > candRect.Right - insetX))
                    {
                        decision.TargetSlot = currentSlot;
                        return decision;
                    }
                }

                if (hitPoint.X >= candRect.Left && hitPoint.X <= candRect.Right)
                {
                    if ((curCenterY < candRect.Top && hitPoint.Y < candRect.Top + insetY) ||
                        (curCenterY > candRect.Bottom && hitPoint.Y > candRect.Bottom - insetY))
                    {
                        decision.TargetSlot = currentSlot;
                        return decision;
                    }
                }
            }

            return decision;
        }

        private void SetMergeTargetControl(DesktopItemControl target)
        {
            if (ReferenceEquals(_mergeTargetControl, target))
            {
                return;
            }

            if (_mergeTargetControl != null)
            {
                _mergeTargetControl.SetMergeTargetHighlight(false);
            }

            _mergeTargetControl = target;
            if (_mergeTargetControl != null)
            {
                _mergeTargetControl.SetMergeTargetHighlight(true);
            }
        }

        private void CommitVisualOrder()
        {
            List<DesktopItem> orderedItems = new List<DesktopItem>(_itemsHost.Children.Count);
            foreach (DesktopItemControl control in _itemsHost.Children)
            {
                orderedItems.Add(control.Model);
            }

            if (orderedItems.Count != _model.Items.Count)
            {
                RefreshItems();
                return;
            }

            bool changed = false;
            for (int index = 0; index < orderedItems.Count; index++)
            {
                if (!ReferenceEquals(orderedItems[index], _model.Items[index]))
                {
                    changed = true;
                    break;
                }
            }

            if (!changed)
            {
                return;
            }

            _model.Items.Clear();
            _model.Items.AddRange(orderedItems);
            NotifyChanged();
        }

        private void CommitVisualOrder(List<DesktopItemControl> previewOrder)
        {
            if (previewOrder == null)
            {
                CommitVisualOrder();
                return;
            }

            if (previewOrder.Count == _itemsHost.Children.Count)
            {
                List<DesktopItem> orderedItems = new List<DesktopItem>(previewOrder.Count);
                for (int index = 0; index < previewOrder.Count; index++)
                {
                    DesktopItemControl control = previewOrder[index];
                    if (control == null || !_itemsHost.Children.Contains(control))
                    {
                        CommitVisualOrder();
                        return;
                    }

                    orderedItems.Add(control.Model);
                }

                _itemsHost.Children.Clear();
                foreach (DesktopItemControl control in previewOrder)
                {
                    ClearItemMotion(control);
                    _itemsHost.Children.Add(control);
                }

                _itemTargetOffsets.Clear();
                _itemOffsetMotions.Clear();

                bool changed = false;
                if (orderedItems.Count == _model.Items.Count)
                {
                    for (int index = 0; index < orderedItems.Count; index++)
                    {
                        if (!ReferenceEquals(orderedItems[index], _model.Items[index]))
                        {
                            changed = true;
                            break;
                        }
                    }
                }
                else
                {
                    changed = true;
                }

                if (!changed)
                {
                    return;
                }

                _model.Items.Clear();
                _model.Items.AddRange(orderedItems);
                NotifyChanged();
                return;
            }

            // 混合模式（部分图标已自定义固定位置）：只重排未固定的自动排序项
            List<DesktopItem> autoOrdered = new List<DesktopItem>(previewOrder.Count);
            foreach (DesktopItemControl control in previewOrder)
            {
                if (control != null && control.Model != null)
                {
                    autoOrdered.Add(control.Model);
                }
            }

            int autoCursor = 0;
            bool hybridChanged = false;
            List<DesktopItem> merged = new List<DesktopItem>(_model.Items.Count);
            for (int i = 0; i < _model.Items.Count; i++)
            {
                DesktopItem existing = _model.Items[i];
                if (existing != null && existing.HasCustomPosition)
                {
                    merged.Add(existing);
                }
                else if (autoCursor < autoOrdered.Count)
                {
                    DesktopItem replacement = autoOrdered[autoCursor++];
                    if (!ReferenceEquals(existing, replacement))
                    {
                        hybridChanged = true;
                    }
                    merged.Add(replacement);
                }
            }

            while (autoCursor < autoOrdered.Count)
            {
                merged.Add(autoOrdered[autoCursor++]);
                hybridChanged = true;
            }

            if (hybridChanged)
            {
                Dictionary<DesktopItem, DesktopItemControl> controlByModel =
                    new Dictionary<DesktopItem, DesktopItemControl>(_itemsHost.Children.Count);
                foreach (UIElement child in _itemsHost.Children)
                {
                    DesktopItemControl ctrl = child as DesktopItemControl;
                    if (ctrl != null && ctrl.Model != null && !controlByModel.ContainsKey(ctrl.Model))
                    {
                        controlByModel[ctrl.Model] = ctrl;
                    }
                }

                List<DesktopItemControl> mergedControls = new List<DesktopItemControl>(merged.Count);
                bool canReorderInPlace = merged.Count == _itemsHost.Children.Count;
                if (canReorderInPlace)
                {
                    for (int i = 0; i < merged.Count; i++)
                    {
                        DesktopItemControl ctrl;
                        if (merged[i] == null || !controlByModel.TryGetValue(merged[i], out ctrl))
                        {
                            canReorderInPlace = false;
                            break;
                        }
                        mergedControls.Add(ctrl);
                    }
                }

                _model.Items.Clear();
                _model.Items.AddRange(merged);
                if (canReorderInPlace)
                {
                    _itemsHost.Children.Clear();
                    for (int i = 0; i < mergedControls.Count; i++)
                    {
                        ClearItemMotion(mergedControls[i]);
                        _itemsHost.Children.Add(mergedControls[i]);
                    }
                    _itemTargetOffsets.Clear();
                    _itemOffsetMotions.Clear();
                }
                else
                {
                    RefreshItems();
                }
                NotifyChanged();
            }
        }

        internal void RemoveItemForRegionMove(DesktopItem item)
        {
            if (item == null || !_model.Items.Remove(item))
            {
                return;
            }

            RefreshItems();
            NotifyChanged();
        }

        private bool AddTransferredItem(DesktopItem item)
        {
            if (item == null)
            {
                return false;
            }

            if (item.IsGroup)
            {
                item.ClearCustomPosition();
                _model.Items.Add(item);
                RefreshItems();
                NotifyChanged();
                return true;
            }

            if (string.IsNullOrWhiteSpace(item.Path))
            {
                return false;
            }

            foreach (DesktopItem existing in DesktopItem.EnumerateLeafItems(_model.Items))
            {
                if (existing != null &&
                    string.Equals(existing.Path, item.Path, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            item.ClearCustomPosition();
            _model.Items.Add(item);
            RefreshItems();
            NotifyChanged();
            return true;
        }

        internal Point PointToDragLayer(Point screenPoint)
        {
            if (_dragLayer == null)
            {
                return new Point(0, 0);
            }

            try
            {
                return _dragLayer.PointFromScreen(screenPoint);
            }
            catch
            {
                return new Point(screenPoint.X, screenPoint.Y);
            }
        }

        private Point PointToItemsHost(Point screenPoint)
        {
            try
            {
                return _itemsHost.PointFromScreen(screenPoint);
            }
            catch
            {
                return new Point(screenPoint.X, screenPoint.Y);
            }
        }

        public void BeginInternalDrag(DesktopItemControl source, Point layerPoint)
        {
            if (_internalDragActive || source == null)
            {
                return;
            }

            CancelPendingGroupHover();
            CloseOpenGroupWindow();
            StopPinHoldTimer();
            _pinDropArmed = false;
            _pinDropByHold = false;
            HidePinTargetVisual();

            ClearAllItemMotions();
            _dragSlotRects = CaptureDragSlotRects();
            _dragAutoFlowControls = null;
            _dragAutoFlowSlotRects = null;
            _dragPreviewOrder = null;
            EnsureAutoFlowDragState();

            Point sourceTopLeft = source.TranslatePoint(new Point(0, 0), _dragLayer);
            _internalDragGrabOffset = new Point(
                layerPoint.X - sourceTopLeft.X,
                layerPoint.Y - sourceTopLeft.Y);
            _pinHoldAnchorScreen = GetCursorScreenPoint();
            _internalDragActive = true;
            _oleFallbackPending = false;
            _oleTransferQueued = false;
            _oleTransferRunning = false;
            _resumeCaptureFromOle = false;
            _lastOlePointerSampleTicks = 0;
            _internalDragSession++;
            _internalDragItem = source;
            _internalDragMouseCaptured = false;

            source.ReleaseMouseCaptureForDrag();
            AttachInternalDragInputHandlers();
            try
            {
                _internalDragMouseCaptured = Mouse.Capture(this, CaptureMode.SubTree);
            }
            catch
            {
                _internalDragMouseCaptured = false;
            }

            if (!_internalDragMouseCaptured)
            {
                source.CaptureMouse();
            }

            DesktopItemControl ghost = source.CreateDragClone();
            ghost.Width = source.ActualWidth > 0 ? source.ActualWidth : source.Width;
            ghost.Height = source.ActualHeight > 0 ? source.ActualHeight : source.Height;
            ghost.Margin = new Thickness(0);
            ghost.Opacity = 0.96;
            ghost.IsHitTestVisible = false;
            ghost.ToolTip = null;
            ghost.ContextMenu = null;

            ClearItemMotion(source);
            source.SetDragPlaceholderState(true);
            source.Opacity = 1.0;
            source.IsHitTestVisible = false;
            Panel.SetZIndex(source, -1);
            _internalDragGhostMotion = new TranslateTransform();
            TransformGroup ghostTransforms = new TransformGroup();
            ghostTransforms.Children.Add(new ScaleTransform(1.06, 1.06));
            ghostTransforms.Children.Add(_internalDragGhostMotion);
            ghost.RenderTransformOrigin = new Point(0.5, 0.5);
            ghost.RenderTransform = ghostTransforms;
            ghost.Effect = InternalDragGhostShadow;

            _internalDragGhost = ghost;
            _internalDragGhostMotion = ghost.RenderTransform as TranslateTransform ??
                _internalDragGhostMotion;
            _dragLayer.Children.Add(ghost);
            Panel.SetZIndex(ghost, 1000000);
            Canvas.SetLeft(ghost, sourceTopLeft.X);
            Canvas.SetTop(ghost, sourceTopLeft.Y);

            SetInteraction(true);
        }

        private void AttachInternalDragInputHandlers()
        {
            PreviewMouseMove += InternalDrag_PreviewMouseMove;
            PreviewMouseLeftButtonUp += InternalDrag_PreviewMouseLeftButtonUp;
            LostMouseCapture += InternalDrag_LostMouseCapture;
        }

        private void DetachInternalDragInputHandlers()
        {
            PreviewMouseMove -= InternalDrag_PreviewMouseMove;
            PreviewMouseLeftButtonUp -= InternalDrag_PreviewMouseLeftButtonUp;
            LostMouseCapture -= InternalDrag_LostMouseCapture;
        }

        private void InternalDrag_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_internalDragActive &&
                !_oleTransferRunning &&
                !_oleFallbackPending &&
                !_oleTransferQueued &&
                Mouse.LeftButton != MouseButtonState.Pressed)
            {
                EndInternalDrag();
            }
        }

        private void InternalDrag_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_internalDragActive || _internalDragItem == null)
            {
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                EndInternalDrag();
                return;
            }

            UpdateInternalDrag(GetCursorScreenPoint());
            e.Handled = true;
        }

        private void InternalDrag_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_internalDragActive || e.ChangedButton != MouseButton.Left)
            {
                return;
            }

            CompleteInternalDrag(GetCursorScreenPoint());
            e.Handled = true;
        }

        public void UpdateInternalDrag(Point screenPoint)
        {
            if (!_internalDragActive || _internalDragItem == null)
            {
                return;
            }

            UpdateDragPointer(screenPoint);

            if (ContainsScreenPoint(screenPoint, InternalDragExitMargin))
            {
                Point hitPoint = GetInternalDragHitPoint(screenPoint);
                if (IsFreeDragModeFor(_internalDragItem))
                {
                    StopPinHoldTimer();
                    DesktopItemControl mergeTarget = FindMergeTargetControl(hitPoint, _internalDragItem);
                    if (mergeTarget != null)
                    {
                        SetMergeTargetControl(mergeTarget);
                        _pinDropArmed = false;
                        _pinDropByHold = false;
                        HidePinTargetVisual();
                    }
                    else
                    {
                        SetMergeTargetControl(null);
                        _pinDropArmed = true;
                        _pinDropByHold = false;
                        _pinDropHostCellPos = ComputePinCellForScreenPoint(screenPoint);
                        ShowOrMovePinTargetVisual(_pinDropHostCellPos, false);
                    }
                    return;
                }

                if (_pinDropArmed)
                {
                    double movedFromArmed = Math.Sqrt(
                        Math.Pow(screenPoint.X - _pinHoldAnchorScreen.X, 2) +
                        Math.Pow(screenPoint.Y - _pinHoldAnchorScreen.Y, 2));
                    if (movedFromArmed > CustomPinArmedBreakDistance)
                    {
                        _pinDropArmed = false;
                        _pinDropByHold = false;
                        HidePinTargetVisual();
                        _internalDragItem.Opacity = 1.0;
                        _pinHoldAnchorScreen = screenPoint;

                        if (_dragSlotRects == null || _dragSlotRects.Count != _itemsHost.Children.Count)
                        {
                            _dragSlotRects = CaptureDragSlotRects();
                        }
                        EnsureAutoFlowDragState();

                        DesktopItemControl mergeAfterBreak = FindMergeTargetControl(hitPoint, _internalDragItem);
                        if (mergeAfterBreak != null)
                        {
                            SetMergeTargetControl(mergeAfterBreak);
                            StopPinHoldTimer();
                            _pendingReorder = null;
                            return;
                        }

                        SetMergeTargetControl(null);
                        QueueReorderPreview(hitPoint);
                        if (IsBlankGridCellForPinHold(screenPoint, _internalDragItem))
                        {
                            StartOrRestartPinHoldTimer();
                        }
                        else
                        {
                            StopPinHoldTimer();
                        }
                    }
                    return;
                }

                if (_dragSlotRects == null || _dragSlotRects.Count != _itemsHost.Children.Count)
                {
                    _dragSlotRects = CaptureDragSlotRects();
                }
                EnsureAutoFlowDragState();

                DesktopItemControl mergeNow = FindMergeTargetControl(hitPoint, _internalDragItem);
                if (mergeNow != null)
                {
                    SetMergeTargetControl(mergeNow);
                    StopPinHoldTimer();
                    _pendingReorder = null;
                    return;
                }

                SetMergeTargetControl(null);
                QueueReorderPreview(hitPoint);

                if (!IsBlankGridCellForPinHold(screenPoint, _internalDragItem))
                {
                    StopPinHoldTimer();
                    _pinHoldAnchorScreen = screenPoint;
                    return;
                }

                double moved = Math.Sqrt(
                    Math.Pow(screenPoint.X - _pinHoldAnchorScreen.X, 2) +
                    Math.Pow(screenPoint.Y - _pinHoldAnchorScreen.Y, 2));
                if (moved > CustomPinHoldMoveTolerance ||
                    _pinHoldTimer == null ||
                    !_pinHoldTimer.IsEnabled)
                {
                    _pinHoldAnchorScreen = screenPoint;
                    StartOrRestartPinHoldTimer();
                }
            }
            else
            {
                StopPinHoldTimer();
                _pinDropArmed = false;
                _pinDropByHold = false;
                HidePinTargetVisual();
                QueueOleFallback();
            }
        }

        private void StartOrRestartPinHoldTimer()
        {
            if (_pinHoldTimer == null)
            {
                _pinHoldTimer = new DispatcherTimer();
                _pinHoldTimer.Interval = TimeSpan.FromMilliseconds(_customPinHoldDelayMs);
                _pinHoldTimer.Tick += PinHoldTimer_Tick;
            }
            else
            {
                _pinHoldTimer.Stop();
                _pinHoldTimer.Interval = TimeSpan.FromMilliseconds(_customPinHoldDelayMs);
            }

            _pinHoldTimer.Start();
        }

        private void StopPinHoldTimer()
        {
            if (_pinHoldTimer != null)
            {
                _pinHoldTimer.Stop();
            }
        }

        private void PinHoldTimer_Tick(object sender, EventArgs e)
        {
            StopPinHoldTimer();
            if (!_internalDragActive || _internalDragItem == null || _mergeTargetControl != null)
            {
                return;
            }

            Point cursor = GetCursorScreenPoint();
            if (!ContainsScreenPoint(cursor, InternalDragExitMargin))
            {
                return;
            }

            Point hitPoint = GetInternalDragHitPoint(cursor);
            if (FindMergeTargetControl(hitPoint, _internalDragItem) != null)
            {
                return;
            }

            if (!IsBlankGridCellForPinHold(cursor, _internalDragItem))
            {
                return;
            }

            _pinDropArmed = true;
            _pinDropByHold = true;
            PreviewAutoFlowForPinHold(_internalDragItem);
            _pinDropHostCellPos = ComputePinCellForScreenPoint(cursor);
            ShowOrMovePinTargetVisual(_pinDropHostCellPos, true);
        }

        private void PreviewAutoFlowForPinHold(DesktopItemControl dragged)
        {
            if (_dragAutoFlowControls == null || _dragAutoFlowSlotRects == null)
            {
                return;
            }

            List<DesktopItemControl> remaining = new List<DesktopItemControl>(_dragAutoFlowControls.Count);
            for (int i = 0; i < _dragAutoFlowControls.Count; i++)
            {
                DesktopItemControl item = _dragAutoFlowControls[i];
                if (item != null && !ReferenceEquals(item, dragged))
                {
                    remaining.Add(item);
                }
            }

            for (int k = 0; k < remaining.Count; k++)
            {
                DesktopItemControl item = remaining[k];
                int anchorIndex = _dragAutoFlowControls.IndexOf(item);
                if (anchorIndex < 0 ||
                    anchorIndex >= _dragAutoFlowSlotRects.Count ||
                    k >= _dragAutoFlowSlotRects.Count)
                {
                    continue;
                }

                double dx = _dragAutoFlowSlotRects[k].X - _dragAutoFlowSlotRects[anchorIndex].X;
                double dy = _dragAutoFlowSlotRects[k].Y - _dragAutoFlowSlotRects[anchorIndex].Y;
                MoveIconToOffset(item, dx, dy, ReorderSlideDurationMs);
            }

            if (dragged != null)
            {
                dragged.Opacity = 0.0;
            }
        }

        private double GetEffectiveItemsHostWidth()
        {
            if (_itemsHost != null && _itemsHost.ActualWidth >= RegionItemsPanel.CellWidth)
            {
                return _itemsHost.ActualWidth;
            }

            if (_itemsScroll != null && _itemsScroll.ActualWidth >= RegionItemsPanel.CellWidth)
            {
                return _itemsScroll.ActualWidth;
            }

            if (_expandedWidth > RegionItemsPanel.CellWidth)
            {
                return Math.Max(RegionItemsPanel.CellWidth, _expandedWidth - 20.0);
            }

            return 320.0;
        }

        internal static bool IsBlankGridCellForPinHold(
            Point visualTopLeftInHost,
            double availableWidth,
            IList<DesktopItem> allItems,
            DesktopItem draggedItem,
            IList<Rect> autoFlowSlotRects)
        {
            double centerX = visualTopLeftInHost.X + 41.0;
            double centerY = visualTopLeftInHost.Y + 47.0;
            if (centerX < 0.0 || centerY < 0.0)
            {
                return false;
            }

            int columns = RegionItemsPanel.GetColumnCount(availableWidth);
            int targetCol = Math.Max(0, Math.Min(columns - 1, (int)Math.Floor(centerX / RegionItemsPanel.CellWidth)));
            int targetRow = Math.Max(0, (int)Math.Floor(centerY / RegionItemsPanel.CellHeight));

            HashSet<long> occupied = new HashSet<long>();
            if (autoFlowSlotRects != null)
            {
                for (int i = 0; i < autoFlowSlotRects.Count; i++)
                {
                    Rect slot = autoFlowSlotRects[i];
                    int col = Math.Max(0, Math.Min(columns - 1, (int)Math.Round(slot.X / RegionItemsPanel.CellWidth)));
                    int row = Math.Max(0, (int)Math.Round(slot.Y / RegionItemsPanel.CellHeight));
                    occupied.Add((((long)row) << 32) | (uint)col);
                }
            }

            if (allItems != null && allItems.Count > 0)
            {
                List<Rect> layoutRects = RegionItemsPanel.ComputeLayoutRects(allItems, availableWidth);
                for (int i = 0; i < allItems.Count && i < layoutRects.Count; i++)
                {
                    DesktopItem item = allItems[i];
                    if (item == null || ReferenceEquals(item, draggedItem) || !item.HasCustomPosition)
                    {
                        continue;
                    }

                    Rect rect = layoutRects[i];
                    int col = Math.Max(0, Math.Min(columns - 1, (int)Math.Round(rect.X / RegionItemsPanel.CellWidth)));
                    int row = Math.Max(0, (int)Math.Round(rect.Y / RegionItemsPanel.CellHeight));
                    occupied.Add((((long)row) << 32) | (uint)col);
                }
            }

            long targetKey = (((long)targetRow) << 32) | (uint)targetCol;
            return !occupied.Contains(targetKey);
        }

        private bool IsBlankGridCellForPinHold(Point screenPoint, DesktopItemControl dragged)
        {
            Point hostCursor = PointToItemsHost(screenPoint);
            Point visualTopLeft = new Point(
                hostCursor.X - _internalDragGrabOffset.X,
                hostCursor.Y - _internalDragGrabOffset.Y);
            double hostWidth = GetEffectiveItemsHostWidth();
            DesktopItem draggedModel = dragged != null ? dragged.Model : null;
            return IsBlankGridCellForPinHold(
                visualTopLeft,
                hostWidth,
                _model != null ? _model.Items : null,
                draggedModel,
                _dragAutoFlowSlotRects);
        }

        private Point ComputePinCellForScreenPoint(Point screenPoint)
        {
            Point hostCursor = PointToItemsHost(screenPoint);
            Point visualTopLeft = new Point(
                hostCursor.X - _internalDragGrabOffset.X,
                hostCursor.Y - _internalDragGrabOffset.Y);
            double hostWidth = GetEffectiveItemsHostWidth();
            DesktopItem dragged = _internalDragItem != null ? _internalDragItem.Model : null;
            return RegionItemsPanel.ComputeCustomPinPosition(
                visualTopLeft,
                hostWidth,
                _model != null ? _model.Items : null,
                dragged);
        }

        private void ShowOrMovePinTargetVisual(Point cellPos, bool byHold)
        {
            if (_dragLayer == null || _itemsHost == null)
            {
                return;
            }

            if (_pinTargetVisual == null)
            {
                _pinTargetBadgeText = new TextBlock
                {
                    Text = "松手固定到此位置",
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(230, 246, 255)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom
                };

                Border badge = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(205, 16, 48, 86)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(190, 96, 190, 255)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6, 2, 6, 2),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 4),
                    Child = _pinTargetBadgeText
                };

                _pinTargetVisual = new Border
                {
                    Width = 82,
                    Height = 94,
                    CornerRadius = new CornerRadius(10),
                    Background = new SolidColorBrush(Color.FromArgb(34, 72, 168, 255)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(215, 108, 200, 255)),
                    BorderThickness = new Thickness(1.5),
                    IsHitTestVisible = false,
                    Child = badge
                };
            }

            if (_pinTargetBadgeText != null)
            {
                _pinTargetBadgeText.Text = byHold ? "松手固定" : "固定此格";
            }

            Point layerTopLeft;
            try
            {
                layerTopLeft = _itemsHost.TranslatePoint(
                    new Point(cellPos.X + 3.0, cellPos.Y + 3.0),
                    _dragLayer);
            }
            catch
            {
                layerTopLeft = new Point(cellPos.X + 3.0, cellPos.Y + 3.0);
            }

            if (!_dragLayer.Children.Contains(_pinTargetVisual))
            {
                _dragLayer.Children.Add(_pinTargetVisual);
            }
            Panel.SetZIndex(_pinTargetVisual, 999999);
            Canvas.SetLeft(_pinTargetVisual, layerTopLeft.X);
            Canvas.SetTop(_pinTargetVisual, layerTopLeft.Y);

            if (_itemsScroll != null)
            {
                double clipW = _itemsScroll.ViewportWidth > 0 ? _itemsScroll.ViewportWidth : _itemsScroll.ActualWidth;
                double clipH = _itemsScroll.ViewportHeight > 0 ? _itemsScroll.ViewportHeight : _itemsScroll.ActualHeight;
                if (clipW > 0 && clipH > 0)
                {
                    try
                    {
                        Point scrollTopLeft = _itemsScroll.TranslatePoint(new Point(0, 0), _dragLayer);
                        Rect targetRect = new Rect(layerTopLeft.X, layerTopLeft.Y, 82.0, 94.0);
                        Rect viewRect = new Rect(scrollTopLeft.X, scrollTopLeft.Y, clipW, clipH);
                        if (!targetRect.IntersectsWith(viewRect))
                        {
                            _pinTargetVisual.Visibility = Visibility.Collapsed;
                            return;
                        }

                        _pinTargetVisual.Clip = new RectangleGeometry(new Rect(
                            scrollTopLeft.X - layerTopLeft.X,
                            scrollTopLeft.Y - layerTopLeft.Y,
                            clipW,
                            clipH));
                    }
                    catch
                    {
                        _pinTargetVisual.Clip = null;
                    }
                }
                else
                {
                    _pinTargetVisual.Clip = null;
                }
            }
            else
            {
                _pinTargetVisual.Clip = null;
            }

            _pinTargetVisual.Visibility = Visibility.Visible;
        }

        private void HidePinTargetVisual()
        {
            if (_pinTargetVisual != null)
            {
                _pinTargetVisual.Visibility = Visibility.Collapsed;
                if (_dragLayer != null && _dragLayer.Children.Contains(_pinTargetVisual))
                {
                    _dragLayer.Children.Remove(_pinTargetVisual);
                }
            }
        }

        public void CompleteInternalDrag(Point screenPoint)
        {
            if (!_internalDragActive)
            {
                return;
            }

            StopPinHoldTimer();
            DesktopItemControl droppedItem = _internalDragItem;
            Point hitPoint = GetInternalDragHitPoint(screenPoint);

            if (_dragSlotRects == null || _dragSlotRects.Count != _itemsHost.Children.Count)
            {
                _dragSlotRects = CaptureDragSlotRects();
            }

            DesktopItemControl liveMergeTarget = FindMergeTargetControl(hitPoint, droppedItem);
            if (!_pinDropArmed && !IsFreeDragModeFor(droppedItem))
            {
                PreviewReorder(hitPoint, droppedItem);
                liveMergeTarget = _mergeTargetControl;
            }

            if ((_pinDropArmed || IsFreeDragModeFor(droppedItem)) &&
                liveMergeTarget == null &&
                droppedItem != null &&
                droppedItem.Model != null)
            {
                Point pinCell = _pinDropByHold
                    ? _pinDropHostCellPos
                    : ComputePinCellForScreenPoint(screenPoint);
                droppedItem.Model.CustomX = pinCell.X;
                droppedItem.Model.CustomY = pinCell.Y;
                FinishInternalDragSession(true);
                RefreshItems();
                NotifyChanged();
                return;
            }

            if (liveMergeTarget != null &&
                droppedItem != null &&
                !ReferenceEquals(liveMergeTarget, droppedItem) &&
                droppedItem.Model != null &&
                !droppedItem.Model.IsGroup &&
                liveMergeTarget.Model != null)
            {
                DesktopItem draggedModel = droppedItem.Model;
                DesktopItem targetModel = liveMergeTarget.Model;
                FinishInternalDragSession(true);
                MergeItemsIntoGroup(draggedModel, targetModel);
                return;
            }

            List<DesktopItemControl> previewOrder = _dragPreviewOrder;
            List<DesktopItemControl> autoFlowControls = _dragAutoFlowControls;
            List<Rect> slotRects = _dragAutoFlowSlotRects;
            bool canAnimateAutoFlowDrop = previewOrder != null &&
                autoFlowControls != null &&
                slotRects != null &&
                previewOrder.Count > 0 &&
                previewOrder.Count == autoFlowControls.Count &&
                previewOrder.Count == slotRects.Count;

            Dictionary<DesktopItemControl, Point> visualPositions = null;
            if (canAnimateAutoFlowDrop)
            {
                visualPositions = new Dictionary<DesktopItemControl, Point>(autoFlowControls.Count);
                Point hostCursor = PointToItemsHost(screenPoint);
                Point droppedVisual = new Point(
                    hostCursor.X - _internalDragGrabOffset.X,
                    hostCursor.Y - _internalDragGrabOffset.Y);

                for (int index = 0; index < autoFlowControls.Count; index++)
                {
                    DesktopItemControl child = autoFlowControls[index];
                    if (child == null)
                    {
                        continue;
                    }

                    if (ReferenceEquals(child, droppedItem))
                    {
                        visualPositions[child] = droppedVisual;
                        continue;
                    }

                    TranslateTransform transform = child.RenderTransform as TranslateTransform;
                    double tx = transform != null ? transform.X : 0.0;
                    double ty = transform != null ? transform.Y : 0.0;
                    visualPositions[child] = new Point(
                        slotRects[index].X + tx,
                        slotRects[index].Y + ty);
                }
            }

            FinishInternalDragSession(!canAnimateAutoFlowDrop);
            CommitVisualOrder(previewOrder);

            if (canAnimateAutoFlowDrop && visualPositions != null)
            {
                for (int newIndex = 0; newIndex < previewOrder.Count; newIndex++)
                {
                    DesktopItemControl item = previewOrder[newIndex];
                    Point visualPos;
                    if (item == null || !visualPositions.TryGetValue(item, out visualPos))
                    {
                        continue;
                    }

                    Point targetPos = new Point(slotRects[newIndex].X, slotRects[newIndex].Y);
                    double dx = visualPos.X - targetPos.X;
                    double dy = visualPos.Y - targetPos.Y;
                    if (Math.Abs(dx) > 0.5 || Math.Abs(dy) > 0.5)
                    {
                        SetItemMotionOffsetImmediate(item, dx, dy);
                        MoveIconToOffset(item, 0.0, 0.0, DropSettleDurationMs);
                    }
                }
            }

            if (!HasActiveIconMotions())
            {
                CancelReorderFrame();
            }
        }

        private void QueueOleFallback()
        {
            if (!_internalDragActive || _oleFallbackPending ||
                _oleTransferQueued || _oleTransferRunning)
            {
                return;
            }

            _oleFallbackPending = true;
            _oleTransferQueued = true;
            DesktopItemControl source = _internalDragItem;
            if (source != null)
            {
                source.ArmOleFallback();
            }

            int session = _internalDragSession;
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate
            {
                _oleTransferQueued = false;
                if (session != _internalDragSession ||
                    !_internalDragActive ||
                    source == null)
                {
                    return;
                }

                if (Mouse.LeftButton != MouseButtonState.Pressed)
                {
                    EndInternalDrag();
                    return;
                }

                if (ContainsScreenPoint(GetCursorScreenPoint(), InternalDragExitMargin))
                {
                    _oleFallbackPending = false;
                    return;
                }

                RunOleTransfer(source, session);
            }));
        }

        private void RunOleTransfer(DesktopItemControl source, int session)
        {
            if (source == null || _oleTransferRunning)
            {
                return;
            }

            _oleTransferRunning = true;
            _oleFallbackPending = false;
            _resumeCaptureFromOle = false;

            ItemDragPayload payload = new ItemDragPayload
            {
                Item = source.Model,
                Source = this,
                Control = source,
                Dropped = false
            };
            DataObject data = new DataObject();
            data.SetData(ItemDragFormat, payload);
            if (ItemStorage.IsManagedPath(source.Model.Path) &&
                (File.Exists(source.Model.Path) || Directory.Exists(source.Model.Path)))
            {
                // 拖到桌面前先摘掉 HIDDEN/SYSTEM，否则外壳移动后会留下一个看不见的桌面文件
                ItemStorage.ClearHiddenSystemAttributes(source.Model.Path);
                StringCollection files = new StringCollection();
                files.Add(source.Model.Path);
                data.SetFileDropList(files);
            }

            ReleaseInternalDragCapture();
            DetachInternalDragInputHandlers();

            bool escapePressed = false;
            QueryContinueDragEventHandler continueDrag = delegate(object sender, QueryContinueDragEventArgs e)
            {
                if (!_internalDragActive || source == null)
                {
                    e.Action = DragAction.Cancel;
                    e.Handled = true;
                    return;
                }

                if (e.EscapePressed)
                {
                    escapePressed = true;
                    return;
                }

                if (!e.EscapePressed &&
                    (e.KeyStates & DragDropKeyStates.LeftMouseButton) != 0 &&
                    ContainsScreenPoint(GetCursorScreenPoint()))
                {
                    _resumeCaptureFromOle = true;
                    e.Action = DragAction.Cancel;
                    e.Handled = true;
                }
            };
            GiveFeedbackEventHandler feedback = delegate(object sender, GiveFeedbackEventArgs e)
            {
                if (_internalDragActive)
                {
                    long now = Stopwatch.GetTimestamp();
                    long elapsedTicks = (now - _lastOlePointerSampleTicks) * TimeSpan.TicksPerSecond /
                        Stopwatch.Frequency;
                    if (_lastOlePointerSampleTicks == 0 ||
                        TimeSpan.FromTicks(elapsedTicks).TotalMilliseconds >= 8.0)
                    {
                        _lastOlePointerSampleTicks = now;
                        UpdateDragPointer(GetCursorScreenPoint());
                    }

                    e.UseDefaultCursors = false;
                    Mouse.SetCursor(Cursors.Hand);
                    e.Handled = true;
                }
            };

            QueryContinueDrag += continueDrag;
            GiveFeedback += feedback;
            DragDropEffects effect = DragDropEffects.None;
            try
            {
                effect = DragDrop.DoDragDrop(
                    this,
                    data,
                    DragDropEffects.Move | DragDropEffects.Copy);
            }
            finally
            {
                QueryContinueDrag -= continueDrag;
                GiveFeedback -= feedback;
                _oleTransferRunning = false;
                _oleFallbackPending = false;
                _lastOlePointerSampleTicks = 0;

                bool resumed = _resumeCaptureFromOle &&
                    _internalDragActive &&
                    session == _internalDragSession &&
                    CaptureInternalDragMouse();
                _resumeCaptureFromOle = false;
                source.ClearOleFallback();
                if (resumed)
                {
                    AttachInternalDragInputHandlers();
                }
                else
                {
                    DesktopItem item = source.Model;
                    Point cursor = GetCursorScreenPoint();
                    bool outside = !ContainsScreenPoint(cursor);
                    bool externalMoveCommitted =
                        ItemStorage.WasExternalMoveCommitted(item);
                    bool shouldRemove =
                        _internalDragActive &&
                        session == _internalDragSession &&
                        ShouldRemoveItemAfterExternalDrop(
                            item,
                            effect,
                            escapePressed,
                            payload.Dropped,
                            outside,
                            IsCursorOverDesktopTarget(),
                            externalMoveCommitted);
                    EndInternalDrag();
                    if (shouldRemove && item != null)
                    {
                        if (IsExternalDesktopReference(item))
                        {
                            RemoveItemAfterDesktopDrop(item);
                        }
                        else
                        {
                            RemoveItem(item);
                        }
                    }

                }

                // 文件没被拖走（取消/复制/拖回窗口）时，把隐藏属性恢复回去
                DesktopItem remaining = source.Model;
                if (remaining != null && _model.Items.Contains(remaining))
                {
                    SynchronizeVisibility(remaining);
                }
            }
        }

        private void UpdateDragPointer(Point screenPoint)
        {
            if (!_internalDragActive || _internalDragGhost == null ||
                _internalDragGhostMotion == null)
            {
                return;
            }

            Point layerPoint = PointToDragLayer(screenPoint);
            double left = Canvas.GetLeft(_internalDragGhost);
            double top = Canvas.GetTop(_internalDragGhost);
            if (double.IsNaN(left))
            {
                left = 0.0;
            }
            if (double.IsNaN(top))
            {
                top = 0.0;
            }

            _internalDragGhostMotion.X = layerPoint.X - _internalDragGrabOffset.X - left;
            _internalDragGhostMotion.Y = layerPoint.Y - _internalDragGrabOffset.Y - top;
        }

        private bool CaptureInternalDragMouse()
        {
            try
            {
                _internalDragMouseCaptured = Mouse.Capture(this, CaptureMode.SubTree);
            }
            catch
            {
                _internalDragMouseCaptured = false;
            }

            if (!_internalDragMouseCaptured && _internalDragItem != null)
            {
                _internalDragItem.CaptureMouse();
            }

            return _internalDragMouseCaptured || (_internalDragItem != null && _internalDragItem.IsMouseCaptured);
        }

        private void ReleaseInternalDragCapture()
        {
            _internalDragMouseCaptured = false;
            if (ReferenceEquals(Mouse.Captured, this))
            {
                Mouse.Capture(null);
            }

            if (_internalDragItem != null)
            {
                _internalDragItem.ReleaseMouseCaptureForDrag();
            }
        }

        private void EndInternalDrag()
        {
            FinishInternalDragSession(true);
        }

        private void FinishInternalDragSession(bool clearMotions)
        {
            if (!_internalDragActive && _internalDragGhost == null)
            {
                return;
            }

            DesktopItemControl source = _internalDragItem;
            StopPinHoldTimer();
            _pinDropArmed = false;
            _pinDropByHold = false;
            HidePinTargetVisual();
            SetMergeTargetControl(null);
            _internalDragActive = false;
            _internalDragItem = null;
            _oleFallbackPending = false;
            _oleTransferQueued = false;
            _oleTransferRunning = false;
            _resumeCaptureFromOle = false;
            _dragPreviewOrder = null;
            _dragAutoFlowControls = null;
            _dragAutoFlowSlotRects = null;
            _dragSlotRects = null;

            if (_internalDragGhost != null)
            {
                _dragLayer.Children.Remove(_internalDragGhost);
                _internalDragGhost = null;
            }
            _internalDragGhostMotion = null;

            DetachInternalDragInputHandlers();
            if (_internalDragMouseCaptured)
            {
                _internalDragMouseCaptured = false;
                ReleaseMouseCapture();
            }

            if (source != null)
            {
                ClearItemMotion(source);
                source.SetDragPlaceholderState(false);
                source.Opacity = 1.0;
                source.IsHitTestVisible = true;
                Panel.SetZIndex(source, 0);
                source.ReleaseMouseCaptureForDrag();
            }

            if (clearMotions)
            {
                ClearAllItemMotions();
                CancelReorderFrame();
            }

            SetInteraction(false);
        }

        private void ClearItemMotion(DesktopItemControl item)
        {
            if (item == null)
            {
                return;
            }

            TranslateTransform transform = item.RenderTransform as TranslateTransform;
            if (transform == null)
            {
                return;
            }

            transform.BeginAnimation(TranslateTransform.XProperty, null);
            transform.BeginAnimation(TranslateTransform.YProperty, null);
            transform.X = 0.0;
            transform.Y = 0.0;
            _itemTargetOffsets.Remove(item);
            _itemOffsetMotions.Remove(item);
        }

        private void ClearAllItemMotions()
        {
            foreach (DesktopItemControl item in _itemsHost.Children)
            {
                ClearItemMotion(item);
            }

            _itemTargetOffsets.Clear();
            _itemOffsetMotions.Clear();
        }

        private Point GetCursorScreenPoint()
        {
            System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
            return new Point(cursor.X, cursor.Y);
        }

        internal bool IsCursorOverDesktopTarget()
        {
            IntPtr overlayWindow = IntPtr.Zero;
            try
            {
                Window owner = Window.GetWindow(this);
                if (owner != null)
                {
                    overlayWindow = new WindowInteropHelper(owner).Handle;
                }
            }
            catch
            {
            }

            return IsCursorOverDesktop(overlayWindow);
        }

        internal static bool IsCursorOverDesktop()
        {
            return IsCursorOverDesktop(IntPtr.Zero);
        }

        private static bool IsCursorOverDesktop(IntPtr overlayWindow)
        {
            System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
            NativeMethods.POINT point = new NativeMethods.POINT
            {
                X = cursor.X,
                Y = cursor.Y
            };

            IntPtr window = NativeMethods.WindowFromPoint(point);
            IntPtr root = NativeMethods.GetAncestor(window, NativeMethods.GA_ROOT);
            if (root == IntPtr.Zero)
            {
                root = window;
            }

            return IsDesktopDropWindow(window, root, overlayWindow);
        }

        internal static bool IsDesktopDropWindow(
            IntPtr windowAtPoint,
            IntPtr rootAtPoint,
            IntPtr overlayWindow)
        {
            if (overlayWindow != IntPtr.Zero &&
                (windowAtPoint == overlayWindow || rootAtPoint == overlayWindow))
            {
                return true;
            }

            return IsDesktopShellWindow(windowAtPoint) ||
                IsDesktopShellWindow(rootAtPoint);
        }

        private static bool IsDesktopShellWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }

            StringBuilder className = new StringBuilder(256);
            NativeMethods.GetClassName(hwnd, className, className.Capacity);
            string value = className.ToString();
            return value == "Progman" || value == "WorkerW" || value == "SHELLDLL_DefView";
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            BeginHeaderDrag(e);
        }

        private void BeginHeaderDrag(MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left ||
                e.ButtonState != MouseButtonState.Pressed)
            {
                return;
            }

            Canvas parent = Parent as Canvas;
            if (parent == null)
            {
                return;
            }

            if (_renameBox != null)
            {
                if (IsRenameBoxSource(e.OriginalSource))
                {
                    return;
                }

                e.Handled = true;
                return;
            }

            _moving = true;
            _moveStart = e.GetPosition(parent);
            _regionStart = new Point(Canvas.GetLeft(this), Canvas.GetTop(this));
            _header.CaptureMouse();
            Mouse.OverrideCursor = Cursors.SizeAll;
            SetInteraction(true);
            if (_moveStartedCallback != null)
            {
                _moveStartedCallback(this);
            }
            e.Handled = true;
        }

        private bool IsRenameBoxSource(object source)
        {
            DependencyObject node = source as DependencyObject;
            return node != null && _renameBox != null &&
                (ReferenceEquals(node, _renameBox) || IsVisualDescendant(node, _renameBox));
        }

        private static bool IsVisualDescendant(DependencyObject node, DependencyObject ancestor)
        {
            while (node != null)
            {
                if (ReferenceEquals(node, ancestor))
                {
                    return true;
                }

                node = System.Windows.Media.VisualTreeHelper.GetParent(node);
            }

            return false;
        }

        private void Header_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_moving)
            {
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                FinishRegionMove();
                return;
            }

            Canvas parent = Parent as Canvas;
            if (parent == null)
            {
                return;
            }

            Point position = e.GetPosition(parent);
            double x = _regionStart.X + (position.X - _moveStart.X);
            double y = _regionStart.Y + (position.Y - _moveStart.Y);
            ClampPosition(ref x, ref y);

            if (_moveCallback != null)
            {
                _moveCallback(this, x, y);
            }
            else
            {
                ApplyPosition(x, y);
            }
        }

        private void Header_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
            {
                return;
            }

            FinishRegionMove();
            e.Handled = true;
        }

        private void FinishRegionMove()
        {
            if (!_moving)
            {
                return;
            }

            _moving = false;
            _header.ReleaseMouseCapture();
            Mouse.OverrideCursor = null;
            if (_moveEndedCallback != null)
            {
                _moveEndedCallback(this);
            }
            SetInteraction(false);
            if (!IsMouseOver)
            {
                SetHover(false);
            }
            NotifyChanged();
        }

        internal static Rect ComputeResizedRect(
            Rect startRect,
            double dx,
            double dy,
            ResizeEdgeFlags edges,
            Rect workspace)
        {
            const double minWidth = 96.0;
            const double minHeight = 72.0;

            double left = startRect.Left;
            double top = startRect.Top;
            double right = startRect.Right;
            double bottom = startRect.Bottom;
            bool hasWork = !workspace.IsEmpty && workspace.Width > 0.0 && workspace.Height > 0.0;

            if ((edges & ResizeEdgeFlags.Left) != 0)
            {
                double newWidth = Math.Max(minWidth, startRect.Width - dx);
                left = right - newWidth;
                if (hasWork && left < workspace.Left)
                {
                    left = workspace.Left;
                    newWidth = Math.Max(minWidth, right - left);
                    left = right - newWidth;
                }
            }
            else if ((edges & ResizeEdgeFlags.Right) != 0)
            {
                double newWidth = Math.Max(minWidth, startRect.Width + dx);
                if (hasWork && left + newWidth > workspace.Right)
                {
                    newWidth = Math.Max(minWidth, workspace.Right - left);
                }
                right = left + newWidth;
            }

            if ((edges & ResizeEdgeFlags.Top) != 0)
            {
                double newHeight = Math.Max(minHeight, startRect.Height - dy);
                top = bottom - newHeight;
                if (hasWork && top < workspace.Top)
                {
                    top = workspace.Top;
                    newHeight = Math.Max(minHeight, bottom - top);
                    top = bottom - newHeight;
                }
            }
            else if ((edges & ResizeEdgeFlags.Bottom) != 0)
            {
                double newHeight = Math.Max(minHeight, startRect.Height + dy);
                if (hasWork && top + newHeight > workspace.Bottom)
                {
                    newHeight = Math.Max(minHeight, workspace.Bottom - top);
                }
                bottom = top + newHeight;
            }

            return new Rect(left, top, Math.Max(minWidth, right - left), Math.Max(minHeight, bottom - top));
        }

        private Point GetCursorInParentCanvas()
        {
            Point screen = GetCursorScreenPoint();
            Canvas parent = Parent as Canvas;
            if (parent != null)
            {
                try
                {
                    return parent.PointFromScreen(screen);
                }
                catch
                {
                }
            }

            return screen;
        }

        private void Resize_DragStarted(object sender, DragStartedEventArgs e)
        {
            Thumb thumb = sender as Thumb;
            ResizeEdgeFlags edges = thumb != null && thumb.Tag is ResizeEdgeFlags
                ? (ResizeEdgeFlags)thumb.Tag
                : (ResizeEdgeFlags.Right | ResizeEdgeFlags.Bottom);

            double left = Canvas.GetLeft(this);
            if (double.IsNaN(left))
            {
                left = _model.X;
            }
            double top = Canvas.GetTop(this);
            if (double.IsNaN(top))
            {
                top = _model.Y;
            }
            double width = double.IsNaN(Width) || Width <= 0 ? ActualWidth : Width;
            double height = double.IsNaN(Height) || Height <= 0 ? ActualHeight : Height;
            if (width <= 0)
            {
                width = _model.Width;
            }
            if (height <= 0)
            {
                height = _model.Height;
            }

            _resizing = true;
            _activeResizeEdges = edges;
            _resizeStartRect = new Rect(left, top, Math.Max(96.0, width), Math.Max(72.0, height));
            _resizeStartCursorInCanvas = GetCursorInParentCanvas();
            SetInteraction(true);
        }

        private void Resize_DragDelta(object sender, DragDeltaEventArgs e)
        {
            if (!_resizing || _activeResizeEdges == ResizeEdgeFlags.None)
            {
                return;
            }

            Point cursor = GetCursorInParentCanvas();
            double dx = cursor.X - _resizeStartCursorInCanvas.X;
            double dy = cursor.Y - _resizeStartCursorInCanvas.Y;

            Rect workspace;
            TryGetWorkspace(out workspace);
            Rect next = ComputeResizedRect(_resizeStartRect, dx, dy, _activeResizeEdges, workspace);

            if (_sizeSnapProvider != null)
            {
                Size snapped = _sizeSnapProvider(this, next.Width, next.Height);
                bool moveX = (_activeResizeEdges & ResizeEdgeFlags.Left) != 0 ||
                    (_activeResizeEdges & ResizeEdgeFlags.Right) != 0;
                bool moveY = (_activeResizeEdges & ResizeEdgeFlags.Top) != 0 ||
                    (_activeResizeEdges & ResizeEdgeFlags.Bottom) != 0;

                double snappedW = moveX ? Math.Max(96.0, snapped.Width) : next.Width;
                double snappedH = moveY ? Math.Max(72.0, snapped.Height) : next.Height;
                double snappedLeft = (_activeResizeEdges & ResizeEdgeFlags.Left) != 0
                    ? _resizeStartRect.Right - snappedW
                    : next.Left;
                double snappedTop = (_activeResizeEdges & ResizeEdgeFlags.Top) != 0
                    ? _resizeStartRect.Bottom - snappedH
                    : next.Top;
                next = new Rect(snappedLeft, snappedTop, snappedW, snappedH);
            }

            Width = next.Width;
            Height = next.Height;
            _model.Width = next.Width;
            _model.Height = next.Height;
            _expandedWidth = next.Width;
            _expandedHeight = next.Height;

            if ((_activeResizeEdges & ResizeEdgeFlags.Left) != 0 ||
                (_activeResizeEdges & ResizeEdgeFlags.Top) != 0)
            {
                ApplyPosition(next.Left, next.Top);
            }

            UpdateCollapsedTitleMaxWidth();
            NotifyLayoutChanged();
        }

        private void Resize_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            _resizing = false;
            _activeResizeEdges = ResizeEdgeFlags.None;

            if (_resizeEndedCallback != null)
            {
                _resizeEndedCallback(this);
            }

            SetInteraction(false);
            if (!IsMouseOver)
            {
                SetHover(false);
            }
            NotifyLayoutChanged();
            NotifyChanged();
        }

        private void Region_MouseEnter(object sender, MouseEventArgs e)
        {
            SetHover(true);
            if (_collapsed &&
                string.Equals(
                    _collapseHoverTrigger,
                    AppConfig.CollapseHoverRow,
                    StringComparison.Ordinal))
            {
                _autoExpanded = true;
                SetCollapsed(false);
            }
        }

        private void Region_MouseLeave(object sender, MouseEventArgs e)
        {
            if (!_moving && !IsResizing)
            {
                SetHover(false);
            }

        }

        private void Child_MouseEnter(object sender, MouseEventArgs e)
        {
            SetHover(true);
        }

        private void Child_MouseLeave(object sender, MouseEventArgs e)
        {
            if (!_moving)
            {
                SetHover(false);
            }
        }

        private void SetHover(bool active)
        {
            if (_hoverActive == active)
            {
                return;
            }

            _hoverActive = active;
            Action<RegionControl, bool> handler = HoverChanged;
            if (handler != null)
            {
                handler(this, active);
            }
        }

        internal void BeginModalDialog()
        {
            _modalDialogDepth++;
            SetInteraction(true);
        }

        internal void EndModalDialog()
        {
            if (_modalDialogDepth > 0)
            {
                _modalDialogDepth--;
            }

            if (_modalDialogDepth == 0 &&
                !HasOpenContextMenu &&
                _renameBox == null &&
                !_internalDragActive)
            {
                SetInteraction(false);
            }
        }

        private void SetInteraction(bool active)
        {
            if (!active && _modalDialogDepth > 0)
            {
                return;
            }

            if (_interactionActive == active)
            {
                return;
            }

            _interactionActive = active;
            Action<RegionControl, bool> handler = InteractionChanged;
            if (handler != null)
            {
                handler(this, active);
            }
        }

        private void RemoveItem(DesktopItem item)
        {
            if (item == null)
            {
                return;
            }

            int index = _model.Items.IndexOf(item);
            if (index < 0 || !_model.Items.Remove(item))
            {
                return;
            }

            // 拖到桌面后 Storage 里那份已经被外壳移走，清单里的旧行同步销账
            if (_manifest != null &&
                !string.IsNullOrWhiteSpace(item.Path) &&
                !File.Exists(item.Path) &&
                !Directory.Exists(item.Path))
            {
                _manifest.Remove(item.Path);
            }

            RefreshItems();

            // 移除分区项 = 不再收纳，恢复文件可见性（原本隐藏的保持隐藏）
            if (!SynchronizeVisibility(item))
            {
                _model.Items.Insert(
                    Math.Min(index, _model.Items.Count),
                    item);
                RefreshItems();
                ShowOperationError(
                    "无法恢复文件显示状态，分区记录已保留。\n" +
                    "文件路径和内容均未改动。",
                    "GhostDesk");
                return;
            }

            if (NotifyChanged())
            {
                return;
            }

            _model.Items.Insert(
                Math.Min(index, _model.Items.Count),
                item);
            RefreshItems();
            SynchronizeVisibility(item);
            ShowOperationError(
                "配置未保存，分区项目未移除。\n\n" +
                GetSaveErrorText(),
                "GhostDesk");
        }

        private bool RemoveItemAfterDesktopDrop(DesktopItem item)
        {
            int index = item == null ? -1 : _model.Items.IndexOf(item);
            if (index < 0)
            {
                return false;
            }

            _model.Items.RemoveAt(index);
            RefreshItems();

            // 拖回桌面 = 移除引用 + 恢复可见性（原本就是隐藏的则保持隐藏）
            if (!SynchronizeVisibility(item))
            {
                _model.Items.Insert(
                    Math.Min(index, _model.Items.Count),
                    item);
                RefreshItems();
                ShowOperationError(
                    "无法恢复文件显示状态，分区记录已保留。\n" +
                    "文件路径和内容均未改动。",
                    "GhostDesk");
                return false;
            }

            if (NotifyChanged())
            {
                return true;
            }

            _model.Items.Insert(
                Math.Min(index, _model.Items.Count),
                item);
            RefreshItems();
            SynchronizeVisibility(item);
            ShowOperationError(
                "配置未保存，分区项目未移除。\n" +
                "桌面文件未做任何改动。\n\n" +
                GetSaveErrorText(),
                "GhostDesk");
            return false;
        }

        private void ShowItemLocation(DesktopItem item)
        {
            if (string.IsNullOrEmpty(item.Path) || item.Path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            try
            {
                string locationPath = DesktopItemControl.ResolveShortcutTargetPath(item.Path);
                if (Directory.Exists(locationPath))
                {
                    Process.Start("explorer.exe", "\"" + locationPath + "\"");
                }
                else
                {
                    Process.Start("explorer.exe", "/select,\"" + locationPath + "\"");
                }
            }
            catch
            {
            }
        }

        private void ClampPosition(ref double x, ref double y)
        {
            Canvas parent = Parent as Canvas;
            double availableWidth = parent != null && parent.ActualWidth > 0.0
                ? parent.ActualWidth
                : SystemParameters.WorkArea.Width;
            double availableHeight = parent != null && parent.ActualHeight > 0.0
                ? parent.ActualHeight
                : SystemParameters.WorkArea.Height;
            double left = 0.0;
            double top = 0.0;
            double right = Math.Max(left, availableWidth - Width);
            double bottom = Math.Max(top, availableHeight - Height);

            if (x < left)
            {
                x = left;
            }
            if (x > right)
            {
                x = right;
            }
            if (y < top)
            {
                y = top;
            }
            if (y > bottom)
            {
                y = bottom;
            }
        }

        internal static bool IsDesktopPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            string desktop = Environment.GetEnvironmentVariable(
                "GHOSTDESK_TEST_DESKTOP_DIR");
            if (string.IsNullOrWhiteSpace(desktop))
            {
                desktop = Environment.GetFolderPath(
                    Environment.SpecialFolder.Desktop);
            }

            if (string.IsNullOrEmpty(desktop))
            {
                return false;
            }

            try
            {
                desktop = Path.GetFullPath(desktop.Trim());
                path = Path.GetFullPath(path.Trim());
            }
            catch
            {
                return false;
            }

            string normalized = path.TrimEnd('\\');
            string normalizedDesktop = desktop.TrimEnd('\\');
            return normalized.StartsWith(normalizedDesktop + "\\", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsExternalDesktopReference(DesktopItem item)
        {
            return item != null &&
                !string.IsNullOrWhiteSpace(item.Path) &&
                !item.Path.StartsWith(
                    "shell:",
                    StringComparison.OrdinalIgnoreCase) &&
                !ItemStorage.IsManagedPath(item.Path) &&
                IsDesktopPath(item.Path);
        }

        internal static bool ShouldRemoveItemAfterExternalDrop(
            DesktopItem item,
            DragDropEffects effect,
            bool escapePressed,
            bool droppedInsideRegion,
            bool outsideRegion,
            bool overDesktop,
            bool externalMoveCommitted)
        {
            if (item == null ||
                item.IsGroup ||
                escapePressed ||
                droppedInsideRegion ||
                !outsideRegion)
            {
                return false;
            }

            // 拖出分区范围：移除引用。桌面上的项顺带恢复可见；外部路径的项只删记录。
            return true;
        }

        private void HandleItemOpen(DesktopItem item)
        {
            CancelPendingGroupHover();
            if (item != null && item.IsGroup)
            {
                OpenGroupFolder(item, false);
                return;
            }

            CloseOpenGroupWindow();
            if (_openCallback != null)
            {
                _openCallback(item);
            }
        }

        private void CancelPendingGroupHover()
        {
            _pendingHoverGroupControl = null;
            if (_groupHoverOpenTimer != null)
            {
                _groupHoverOpenTimer.Stop();
            }
        }

        private void CloseOpenGroupWindow()
        {
            if (_itemsHost != null)
            {
                _itemsHost.Effect = null;
                _itemsHost.Opacity = 1.0;
            }

            if (_openGroupWindow != null)
            {
                try
                {
                    _openGroupWindow.Close();
                }
                catch
                {
                }
                _openGroupWindow = null;
            }
        }

        private void GroupTile_HoverEntered(DesktopItemControl control)
        {
            if (control == null ||
                control.Model == null ||
                !control.Model.IsGroup ||
                _internalDragActive ||
                _moving ||
                IsResizing ||
                _renameBox != null ||
                HasOpenContextMenu ||
                _collapsed)
            {
                return;
            }

            if (_openGroupWindow != null && ReferenceEquals(_openGroupWindow.GroupModel, control.Model))
            {
                return;
            }

            CancelPendingGroupHover();
            if (_groupHoverOpenDelayMs <= 0)
            {
                OpenGroupFolder(control.Model, true);
                return;
            }

            _pendingHoverGroupControl = control;
            if (_groupHoverOpenTimer == null)
            {
                _groupHoverOpenTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(_groupHoverOpenDelayMs)
                };
                _groupHoverOpenTimer.Tick += GroupHoverOpenTimer_Tick;
            }
            else
            {
                _groupHoverOpenTimer.Interval = TimeSpan.FromMilliseconds(_groupHoverOpenDelayMs);
            }
            _groupHoverOpenTimer.Start();
        }

        private void GroupTile_HoverLeft(DesktopItemControl control)
        {
            if (ReferenceEquals(_pendingHoverGroupControl, control))
            {
                CancelPendingGroupHover();
            }
        }

        private void GroupHoverOpenTimer_Tick(object sender, EventArgs e)
        {
            DesktopItemControl target = _pendingHoverGroupControl;
            CancelPendingGroupHover();
            if (target == null ||
                target.Model == null ||
                !target.Model.IsGroup ||
                _internalDragActive ||
                _moving ||
                IsResizing ||
                _renameBox != null ||
                HasOpenContextMenu ||
                _collapsed ||
                !target.IsMouseOver)
            {
                return;
            }

            OpenGroupFolder(target.Model, true);
        }

        private void CreateEmptyGroup_Click(object sender, RoutedEventArgs e)
        {
            GlassPromptWindow dialog = new GlassPromptWindow(
                "新建图标分组",
                new GlassPromptField
                {
                    Label = "分组名称",
                    Value = "新分组"
                });
            Window owner = Window.GetWindow(this);
            if (owner != null)
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }

            BeginModalDialog();
            bool? result;
            try
            {
                result = dialog.ShowDialog();
            }
            finally
            {
                EndModalDialog();
            }

            if (result != true)
            {
                return;
            }

            string[] values = dialog.GetValues();
            string name = values.Length > 0 ? (values[0] ?? "").Trim() : "";
            if (string.IsNullOrEmpty(name))
            {
                name = "新分组";
            }

            DesktopItem group = new DesktopItem
            {
                Type = DesktopItem.TypeGroup,
                Path = "",
                OriginalPath = "",
                Name = name,
                Aliases = "",
                IconPath = "",
                ExternalReference = false,
                HiddenByGhostDesk = false,
                Children = new List<DesktopItem>()
            };

            _model.Items.Add(group);
            RefreshItems();
            NotifyChanged();
        }

        internal void StartGroupDragFromPopup(DesktopItem group, Point screenPoint)
        {
            CancelPendingGroupHover();
            _suppressRefreshOnGroupClose = true;
            try
            {
                CloseOpenGroupWindow();
            }
            finally
            {
                _suppressRefreshOnGroupClose = false;
            }

            if (group == null || !group.IsGroup || _itemsHost == null)
            {
                return;
            }

            DesktopItemControl targetControl = null;
            foreach (UIElement el in _itemsHost.Children)
            {
                DesktopItemControl ctrl = el as DesktopItemControl;
                if (ctrl != null && ReferenceEquals(ctrl.Model, group))
                {
                    targetControl = ctrl;
                    break;
                }
            }

            if (targetControl == null)
            {
                return;
            }

            BeginInternalDrag(targetControl, PointToDragLayer(screenPoint));
            if (_internalDragActive)
            {
                double w = targetControl.ActualWidth > 0 ? targetControl.ActualWidth : 82.0;
                double h = targetControl.ActualHeight > 0 ? targetControl.ActualHeight : 94.0;
                _internalDragGrabOffset = new Point(w * 0.5, h * 0.35);
                if (IsFreeDragModeFor(targetControl))
                {
                    UpdateInternalDrag(screenPoint);
                }
                else
                {
                    UpdateDragPointer(screenPoint);
                }
            }
        }

        internal void OpenGroupFolder(DesktopItem group)
        {
            OpenGroupFolder(group, false);
        }

        internal void OpenGroupFolder(DesktopItem group, bool openedByHover)
        {
            if (group == null || !group.IsGroup)
            {
                return;
            }

            CancelPendingGroupHover();
            CloseOpenGroupWindow();

            Rect anchorRect = new Rect(400, 300, 82, 94);
            DesktopItemControl targetControl = null;
            foreach (UIElement el in _itemsHost.Children)
            {
                DesktopItemControl ctrl = el as DesktopItemControl;
                if (ctrl != null && ReferenceEquals(ctrl.Model, group))
                {
                    targetControl = ctrl;
                    break;
                }
            }

            if (targetControl != null)
            {
                try
                {
                    Point tl = targetControl.PointToScreen(new Point(0, 0));
                    Point br = targetControl.PointToScreen(
                        new Point(
                            targetControl.ActualWidth > 0 ? targetControl.ActualWidth : 82,
                            targetControl.ActualHeight > 0 ? targetControl.ActualHeight : 94));
                    anchorRect = new Rect(tl, br);
                }
                catch
                {
                }
            }

            Rect parentRect = anchorRect;
            try
            {
                Point rtl = PointToScreen(new Point(0, 0));
                Point rbr = PointToScreen(
                    new Point(
                        ActualWidth > 0 ? ActualWidth : _expandedWidth,
                        ActualHeight > 0 ? ActualHeight : _expandedHeight));
                parentRect = new Rect(rtl, rbr);
            }
            catch
            {
            }

            bool showExtensions = ShouldShowExtensions();
            bool groupMutated = false;
            Brush regionBg = _surfaceBorder != null ? _surfaceBorder.Background : Background;
            Brush regionBorder = _surfaceBorder != null ? _surfaceBorder.BorderBrush : BorderBrush;
            Effect regionEffect = _surfaceBorder != null ? _surfaceBorder.Effect : Effect;
            GroupFolderWindow popup = new GroupFolderWindow(
                group,
                anchorRect,
                parentRect,
                regionBg,
                regionBorder,
                regionEffect,
                openedByHover,
                delegate(DesktopItem child)
                {
                    if (_openCallback != null)
                    {
                        _openCallback(child);
                    }
                },
                delegate(DesktopItem child)
                {
                    groupMutated = true;
                    RemoveChildFromGroup(group, child);
                },
                ShowItemLocation,
                delegate(DesktopItem child)
                {
                    bool ok = RestoreChildFromGroupToDesktop(group, child);
                    if (ok)
                    {
                        groupMutated = true;
                    }
                    return ok;
                },
                _addToLaunchCallback,
                _launchTargetsProvider,
                showExtensions,
                delegate
                {
                    groupMutated = true;
                    RefreshItems();
                    NotifyChanged();
                },
                delegate(DesktopItem child)
                {
                    groupMutated = true;
                    MoveItemOutOfGroup(group, child);
                },
                delegate(string filePath)
                {
                    groupMutated = true;
                    AddPathToGroup(group, filePath);
                },
                delegate(DesktopItem externalItem)
                {
                    bool added = AddExternalItemToGroup(group, externalItem);
                    if (added)
                    {
                        groupMutated = true;
                    }
                    return added;
                },
                delegate(Point screenPt)
                {
                    StartGroupDragFromPopup(group, screenPt);
                },
                NotifyItemPathRenamed);

            Window owner = Window.GetWindow(this);
            if (owner != null && owner.IsVisible)
            {
                popup.Owner = owner;
            }

            _openGroupWindow = popup;
            if (_itemsHost != null)
            {
                _itemsHost.Effect = GroupBackdropBlur;
                _itemsHost.Opacity = 0.22;
            }
            BeginModalDialog();
            popup.Closed += delegate
            {
                bool isCurrentPopup = ReferenceEquals(_openGroupWindow, popup);
                if (isCurrentPopup)
                {
                    _openGroupWindow = null;
                    if (_itemsHost != null)
                    {
                        _itemsHost.Effect = null;
                        _itemsHost.Opacity = 1.0;
                    }
                }
                EndModalDialog();
                if (!_suppressRefreshOnGroupClose && groupMutated)
                {
                    RefreshItems();
                    NotifyChanged();
                }
            };
            popup.Show();
            if (!openedByHover)
            {
                popup.Activate();
            }
        }

        internal void MergeItemsIntoGroup(DesktopItem dragged, DesktopItem target)
        {
            if (dragged == null || target == null ||
                ReferenceEquals(dragged, target) || dragged.IsGroup)
            {
                return;
            }

            int targetIndex = _model.Items.IndexOf(target);
            if (targetIndex < 0 || !_model.Items.Contains(dragged))
            {
                return;
            }

            _model.Items.Remove(dragged);
            dragged.ClearCustomPosition();

            if (target.IsGroup)
            {
                List<DesktopItem> children = target.EnsureChildren();
                if (!children.Contains(dragged))
                {
                    children.Add(dragged);
                }
            }
            else
            {
                int replacedIndex = _model.Items.IndexOf(target);
                if (replacedIndex < 0)
                {
                    replacedIndex = Math.Min(targetIndex, _model.Items.Count);
                }

                double? groupX = target.HasCustomPosition ? target.CustomX : (double?)null;
                double? groupY = target.HasCustomPosition ? target.CustomY : (double?)null;
                target.ClearCustomPosition();

                DesktopItem group = new DesktopItem
                {
                    Type = DesktopItem.TypeGroup,
                    Path = "",
                    OriginalPath = "",
                    Name = "新分组",
                    Aliases = "",
                    IconPath = "",
                    ExternalReference = false,
                    HiddenByGhostDesk = false,
                    CustomX = groupX,
                    CustomY = groupY,
                    Children = new List<DesktopItem> { target, dragged }
                };

                _model.Items.Remove(target);
                _model.Items.Insert(Math.Min(replacedIndex, _model.Items.Count), group);
            }

            RefreshItems();
            NotifyChanged();
        }

        internal void PopulateMoveToGroupMenu(MenuItem parent, DesktopItem item)
        {
            parent.Items.Clear();
            if (item == null || item.IsGroup)
            {
                parent.IsEnabled = false;
                return;
            }

            int groupCount = 0;
            foreach (DesktopItem candidate in _model.Items)
            {
                if (candidate == null || !candidate.IsGroup)
                {
                    continue;
                }

                groupCount++;
                DesktopItem targetGroup = candidate;
                MenuItem menuItem = new MenuItem
                {
                    Header = string.IsNullOrWhiteSpace(targetGroup.Name) ? "新分组" : targetGroup.Name
                };
                menuItem.Click += delegate { MoveItemIntoGroup(item, targetGroup); };
                parent.Items.Add(menuItem);
            }

            if (groupCount > 0)
            {
                parent.Items.Add(new Separator());
            }

            MenuItem createAndMove = new MenuItem { Header = "+ 新建分组并移入..." };
            createAndMove.Click += delegate { CreateGroupWithItem(item); };
            parent.Items.Add(createAndMove);
            parent.IsEnabled = true;
        }

        internal void MoveItemIntoGroup(DesktopItem item, DesktopItem targetGroup)
        {
            if (item == null || targetGroup == null ||
                item.IsGroup || !targetGroup.IsGroup ||
                !_model.Items.Contains(item) || !_model.Items.Contains(targetGroup))
            {
                return;
            }

            _model.Items.Remove(item);
            item.ClearCustomPosition();
            List<DesktopItem> children = targetGroup.EnsureChildren();
            if (!children.Contains(item))
            {
                children.Add(item);
            }

            RefreshItems();
            NotifyChanged();
        }

        internal void CreateGroupWithItem(DesktopItem item)
        {
            if (item == null || item.IsGroup || !_model.Items.Contains(item))
            {
                return;
            }

            GlassPromptWindow dialog = new GlassPromptWindow(
                "新建分组并移入",
                new GlassPromptField
                {
                    Label = "分组名称",
                    Value = "新分组"
                });
            Window owner = Window.GetWindow(this);
            if (owner != null)
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }

            BeginModalDialog();
            bool? result;
            try
            {
                result = dialog.ShowDialog();
            }
            finally
            {
                EndModalDialog();
            }

            if (result != true)
            {
                return;
            }

            string[] values = dialog.GetValues();
            string name = values.Length > 0 ? (values[0] ?? "").Trim() : "";
            if (string.IsNullOrEmpty(name))
            {
                name = "新分组";
            }

            int idx = _model.Items.IndexOf(item);
            if (idx < 0)
            {
                return;
            }

            CreateGroupWithItemCore(item, name);
        }

        internal DesktopItem CreateGroupWithItemCore(DesktopItem item, string name)
        {
            if (item == null || item.IsGroup || _model.Items == null)
            {
                return null;
            }

            int idx = _model.Items.IndexOf(item);
            if (idx < 0)
            {
                return null;
            }

            string finalName = string.IsNullOrWhiteSpace(name) ? "新分组" : name.Trim();
            double? groupX = item.HasCustomPosition ? item.CustomX : (double?)null;
            double? groupY = item.HasCustomPosition ? item.CustomY : (double?)null;
            item.ClearCustomPosition();

            DesktopItem group = new DesktopItem
            {
                Type = DesktopItem.TypeGroup,
                Path = "",
                OriginalPath = "",
                Name = finalName,
                Aliases = "",
                IconPath = "",
                ExternalReference = false,
                HiddenByGhostDesk = false,
                CustomX = groupX,
                CustomY = groupY,
                Children = new List<DesktopItem> { item }
            };

            _model.Items.RemoveAt(idx);
            _model.Items.Insert(idx, group);
            RefreshItems();
            NotifyChanged();
            return group;
        }

        internal void CollapseGroupIfSingleOrEmpty(DesktopItem group)
        {
            if (group == null || !group.IsGroup)
            {
                return;
            }

            int groupIndex = _model.Items.IndexOf(group);
            if (groupIndex < 0)
            {
                return;
            }

            int count = group.Children == null ? 0 : group.Children.Count;
            if (count == 0)
            {
                _model.Items.RemoveAt(groupIndex);
            }
            else if (count == 1)
            {
                DesktopItem remaining = group.Children[0];
                _model.Items.RemoveAt(groupIndex);
                if (remaining != null && !remaining.IsGroup)
                {
                    if (group.HasCustomPosition)
                    {
                        remaining.CustomX = group.CustomX;
                        remaining.CustomY = group.CustomY;
                    }
                    else
                    {
                        remaining.ClearCustomPosition();
                    }
                    _model.Items.Insert(groupIndex, remaining);
                }
            }
        }

        private int FindVisualInsertIndexForUnpinned(
            int targetRank,
            IList<Rect> layoutRects,
            int columns,
            DesktopItem excludeItem)
        {
            if (_model.Items == null || layoutRects == null)
            {
                return 0;
            }

            int reducedIndex = 0;
            for (int i = 0; i < _model.Items.Count; i++)
            {
                DesktopItem candidate = _model.Items[i];
                if (ReferenceEquals(candidate, excludeItem))
                {
                    continue;
                }

                if (candidate != null &&
                    !candidate.HasCustomPosition &&
                    i < layoutRects.Count)
                {
                    int rank = RegionItemsPanel.GetCellRank(layoutRects[i], columns);
                    if (rank > targetRank)
                    {
                        return reducedIndex;
                    }
                }

                reducedIndex++;
            }

            return reducedIndex;
        }

        internal void SetIconLayoutMode(string mode)
        {
            string normalized = ConfigStore.NormalizeIconLayoutMode(mode);
            bool enteringFree = string.Equals(
                normalized,
                RegionConfig.LayoutFree,
                StringComparison.OrdinalIgnoreCase);

            if (enteringFree && !_model.IsFreeLayout && _itemsHost != null)
            {
                double hostWidth = GetEffectiveItemsHostWidth();
                List<Rect> rects = RegionItemsPanel.ComputeLayoutRects(_model.Items, hostWidth);
                for (int i = 0; i < _model.Items.Count && i < rects.Count; i++)
                {
                    DesktopItem item = _model.Items[i];
                    if (item != null && !item.HasCustomPosition)
                    {
                        item.CustomX = Math.Round(rects[i].X, 1);
                        item.CustomY = Math.Round(rects[i].Y, 1);
                    }
                }
            }
            else if (!enteringFree && _model.IsFreeLayout)
            {
                // 从「固定摆放」切回「自动排序」时按当前视觉顺序解除全部固定。
                SortItemsByVisualOrderAndClearCustomPositions();
            }

            _model.IconLayoutMode = normalized;
            RefreshItems();
            NotifyChanged();
        }

        private void SortItemsByVisualOrderAndClearCustomPositions()
        {
            if (_model.Items == null || _model.Items.Count == 0)
            {
                return;
            }

            double hostWidth = GetEffectiveItemsHostWidth();
            int columns = RegionItemsPanel.GetColumnCount(hostWidth);
            List<Rect> rects = RegionItemsPanel.ComputeLayoutRects(_model.Items, hostWidth);
            List<KeyValuePair<int, int>> indexed = new List<KeyValuePair<int, int>>(_model.Items.Count);
            for (int i = 0; i < _model.Items.Count; i++)
            {
                int rank = i < rects.Count
                    ? RegionItemsPanel.GetCellRank(rects[i], columns)
                    : i;
                indexed.Add(new KeyValuePair<int, int>(rank, i));
            }

            indexed.Sort(delegate(KeyValuePair<int, int> a, KeyValuePair<int, int> b)
            {
                int cmp = a.Key.CompareTo(b.Key);
                return cmp != 0 ? cmp : a.Value.CompareTo(b.Value);
            });

            List<DesktopItem> reordered = new List<DesktopItem>(_model.Items.Count);
            for (int i = 0; i < indexed.Count; i++)
            {
                DesktopItem item = _model.Items[indexed[i].Value];
                if (item != null)
                {
                    item.ClearCustomPosition();
                }
                reordered.Add(item);
            }

            _model.Items.Clear();
            _model.Items.AddRange(reordered);
        }

        internal void TidyAutoSortItems()
        {
            _model.IconLayoutMode = RegionConfig.LayoutAuto;
            SortItemsByVisualOrderAndClearCustomPositions();
            RefreshItems();
            NotifyChanged();
        }

        internal void PinItemAtCurrentPosition(DesktopItem item)
        {
            if (item == null || _model.Items == null)
            {
                return;
            }

            int index = _model.Items.IndexOf(item);
            if (index < 0)
            {
                return;
            }

            double hostWidth = GetEffectiveItemsHostWidth();
            List<Rect> rects = RegionItemsPanel.ComputeLayoutRects(_model.Items, hostWidth);
            if (index < rects.Count)
            {
                item.CustomX = Math.Round(rects[index].X, 1);
                item.CustomY = Math.Round(rects[index].Y, 1);
                RefreshItems();
                NotifyChanged();
            }
        }

        internal void ClearItemCustomPosition(DesktopItem item)
        {
            if (item == null || !item.HasCustomPosition || _model.Items == null)
            {
                return;
            }

            int currentIndex = _model.Items.IndexOf(item);
            if (currentIndex < 0)
            {
                return;
            }

            double hostWidth = GetEffectiveItemsHostWidth();
            int columns = RegionItemsPanel.GetColumnCount(hostWidth);
            List<Rect> rects = RegionItemsPanel.ComputeLayoutRects(_model.Items, hostWidth);
            int targetRank = currentIndex < rects.Count
                ? RegionItemsPanel.GetCellRank(rects[currentIndex], columns)
                : int.MaxValue;
            int insertIndex = FindVisualInsertIndexForUnpinned(targetRank, rects, columns, item);

            item.ClearCustomPosition();
            _model.Items.RemoveAt(currentIndex);
            if (insertIndex > _model.Items.Count)
            {
                insertIndex = _model.Items.Count;
            }
            _model.Items.Insert(insertIndex, item);
            RefreshItems();
            NotifyChanged();
        }

        internal void MoveItemOutOfGroup(DesktopItem group, DesktopItem child)
        {
            if (group == null || child == null ||
                !group.IsGroup || group.Children == null ||
                !group.Children.Remove(child))
            {
                return;
            }

            child.ClearCustomPosition();
            int groupIndex = _model.Items.IndexOf(group);
            if (groupIndex < 0)
            {
                _model.Items.Add(child);
            }
            else if (group.HasCustomPosition)
            {
                double hostWidth = GetEffectiveItemsHostWidth();
                int columns = RegionItemsPanel.GetColumnCount(hostWidth);
                List<Rect> rects = RegionItemsPanel.ComputeLayoutRects(_model.Items, hostWidth);
                int groupRank = groupIndex < rects.Count
                    ? RegionItemsPanel.GetCellRank(rects[groupIndex], columns)
                    : int.MaxValue;
                int insertIndex = FindVisualInsertIndexForUnpinned(groupRank, rects, columns, null);
                if (insertIndex > _model.Items.Count)
                {
                    insertIndex = _model.Items.Count;
                }
                _model.Items.Insert(insertIndex, child);
            }
            else
            {
                _model.Items.Insert(groupIndex + 1, child);
            }

            CollapseGroupIfSingleOrEmpty(group);

            RefreshItems();
            NotifyChanged();
        }

        internal void DissolveGroup(DesktopItem group)
        {
            if (group == null || !group.IsGroup)
            {
                return;
            }

            int groupIndex = _model.Items.IndexOf(group);
            if (groupIndex < 0)
            {
                return;
            }

            List<DesktopItem> children = group.Children != null
                ? new List<DesktopItem>(group.Children)
                : new List<DesktopItem>();

            int insertBase = groupIndex;
            if (group.HasCustomPosition)
            {
                double hostWidth = GetEffectiveItemsHostWidth();
                int columns = RegionItemsPanel.GetColumnCount(hostWidth);
                List<Rect> rects = RegionItemsPanel.ComputeLayoutRects(_model.Items, hostWidth);
                int groupRank = groupIndex < rects.Count
                    ? RegionItemsPanel.GetCellRank(rects[groupIndex], columns)
                    : int.MaxValue;
                insertBase = FindVisualInsertIndexForUnpinned(groupRank, rects, columns, group);
            }

            _model.Items.RemoveAt(groupIndex);
            if (insertBase > _model.Items.Count)
            {
                insertBase = _model.Items.Count;
            }

            int offset = 0;
            for (int i = 0; i < children.Count; i++)
            {
                DesktopItem child = children[i];
                if (child != null && !child.IsGroup)
                {
                    child.ClearCustomPosition();
                    _model.Items.Insert(insertBase + offset, child);
                    offset++;
                }
            }

            RefreshItems();
            NotifyChanged();
        }

        internal void RemoveEmptyGroup(DesktopItem group)
        {
            if (group == null || !group.IsGroup)
            {
                return;
            }

            if (group.Children != null && group.Children.Count > 0)
            {
                return;
            }

            if (_model.Items.Remove(group))
            {
                RefreshItems();
                NotifyChanged();
            }
        }

        internal void RestoreGroupItemsToDesktop(DesktopItem group)
        {
            if (group == null || !group.IsGroup || group.Children == null)
            {
                return;
            }

            List<DesktopItem> children = new List<DesktopItem>(group.Children);
            foreach (DesktopItem child in children)
            {
                if (child != null)
                {
                    RestoreChildFromGroupToDesktop(group, child);
                }
            }
        }

        private void RemoveChildFromGroup(DesktopItem group, DesktopItem child)
        {
            if (group == null || child == null ||
                group.Children == null || !group.Children.Remove(child))
            {
                return;
            }

            SynchronizeVisibility(child);
            CollapseGroupIfSingleOrEmpty(group);

            RefreshItems();
            NotifyChanged();
        }

        private bool RestoreChildFromGroupToDesktop(DesktopItem group, DesktopItem child)
        {
            if (group == null || child == null || group.Children == null)
            {
                return false;
            }

            int index = group.Children.IndexOf(child);
            if (index < 0)
            {
                return false;
            }

            string storedPath = ItemStorage.NormalizePath(child.Path);
            if (!string.IsNullOrEmpty(storedPath) &&
                ItemStorage.IsManagedPath(storedPath) &&
                (File.Exists(storedPath) || Directory.Exists(storedPath)))
            {
                try
                {
                    string destination = ItemStorage.MoveToDesktop(child);
                    StorageSafety.ClearHiddenAttribute(destination);
                    if (_manifest != null)
                    {
                        _manifest.Remove(storedPath);
                    }
                }
                catch (Exception ex)
                {
                    ShowOperationError(
                        "无法把文件放回桌面，分组记录已保留。\n" +
                        child.Name + "\n\n" + ex.Message,
                        "GhostDesk");
                    return false;
                }
            }

            group.Children.RemoveAt(index);
            if (!SynchronizeVisibility(child))
            {
                group.Children.Insert(Math.Min(index, group.Children.Count), child);
                return false;
            }

            CollapseGroupIfSingleOrEmpty(group);

            RefreshItems();
            NotifyChanged();
            return true;
        }

        private void AddPathToGroup(DesktopItem group, string path)
        {
            if (group == null || !group.IsGroup || string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            int beforeCount = _model.Items.Count;
            AddPath(path);
            if (_model.Items.Count > beforeCount)
            {
                DesktopItem added = _model.Items[_model.Items.Count - 1];
                if (added != null && !added.IsGroup)
                {
                    _model.Items.RemoveAt(_model.Items.Count - 1);
                    group.EnsureChildren().Add(added);
                    RefreshItems();
                    NotifyChanged();
                }
            }
        }

        private bool AddExternalItemToGroup(DesktopItem group, DesktopItem item)
        {
            if (group == null || !group.IsGroup || item == null || item.IsGroup ||
                string.IsNullOrWhiteSpace(item.Path))
            {
                return false;
            }

            foreach (DesktopItem existing in DesktopItem.EnumerateLeafItems(_model.Items))
            {
                if (existing != null &&
                    string.Equals(existing.Path, item.Path, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            group.EnsureChildren().Add(item);
            RefreshItems();
            NotifyChanged();
            return true;
        }

        internal bool ContainsScreenPoint(Point screenPoint)
        {
            return ContainsScreenPoint(screenPoint, 0.0);
        }

        internal bool ContainsScreenPoint(Point screenPoint, double margin)
        {
            try
            {
                Point local = PointFromScreen(screenPoint);
                return local.X >= -margin && local.X <= ActualWidth + margin &&
                       local.Y >= -margin && local.Y <= ActualHeight + margin;
            }
            catch
            {
                return IsMouseOver;
            }
        }

        private bool NotifyChanged()
        {
            if (_changeCallback != null)
            {
                return _changeCallback();
            }

            return true;
        }

        private bool ShouldShowExtensions()
        {
            return !string.Equals(
                _model.ShowExtensions,
                "false",
                StringComparison.OrdinalIgnoreCase);
        }

        private static SolidColorBrush CreateBrush(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// 应用玻璃/磨砂/纯色材质：分区自身有覆盖值时用它，否则用全局默认。
        /// 不透明度默认 25、底色 30、描边 60、阴影 32 时与旧版外观完全一致。
        /// </summary>
        public void ApplyMaterial(AppConfig config)
        {
            string preset = ConfigStore.NormalizeMaterialPreset(_model.MaterialPreset);
            if (string.IsNullOrEmpty(preset) && config != null)
            {
                preset = ConfigStore.NormalizeMaterialPreset(config.MaterialPreset);
            }

            if (string.IsNullOrEmpty(preset))
            {
                preset = AppConfig.MaterialGlass;
            }

            int opacity = ResolveMaterialValue(
                _model.MaterialOpacity,
                config == null ? null : config.MaterialOpacity,
                AppConfig.DefaultMaterialOpacity);
            int tint = ResolveMaterialValue(
                _model.MaterialTint,
                config == null ? null : config.MaterialTint,
                AppConfig.DefaultMaterialTint);
            int border = ResolveMaterialValue(
                _model.MaterialBorder,
                config == null ? null : config.MaterialBorder,
                AppConfig.DefaultMaterialBorder);
            int shadow = ResolveMaterialValue(
                _model.MaterialShadow,
                config == null ? null : config.MaterialShadow,
                AppConfig.DefaultMaterialShadow);

            // 背景至少留 5%：完全透明会让分区看起来只剩标题栏，也容易点穿到桌面
            Brush bg = CreateMaterialBackground(preset, Math.Max(5, opacity), tint);
            Brush borderBrush = CreateMaterialBorderBrush(preset, border);
            Effect shadowEffect = CreateMaterialShadow(shadow);
            if (_surfaceBorder != null)
            {
                _surfaceBorder.Background = bg;
                _surfaceBorder.BorderBrush = borderBrush;
                _surfaceBorder.Effect = shadowEffect;
            }
            else
            {
                Background = bg;
                BorderBrush = borderBrush;
                Effect = shadowEffect;
            }
        }

        private static int ResolveMaterialValue(int? regionValue, int? globalValue, int fallback)
        {
            int value = regionValue.HasValue
                ? regionValue.Value
                : (globalValue.HasValue ? globalValue.Value : fallback);
            return Math.Max(0, Math.Min(100, value));
        }

        private static byte ClampByte(double value)
        {
            if (value <= 0.0)
            {
                return 0;
            }

            if (value >= 255.0)
            {
                return 255;
            }

            return (byte)Math.Round(value);
        }

        /// <summary>底色深浅：tint 0 更亮、100 更深，30 为原有效果。</summary>
        private static double MaterialDarkFactor(int tint)
        {
            return 1.0 + ((30.0 - tint) / 100.0 * 0.8);
        }

        /// <summary>
        /// 渲染用 alpha 下限：分层窗口里 alpha=0 的像素会被系统判定为"点不中"，
        /// 右键会穿透到桌面菜单，所以最透明也要留 1。
        /// </summary>
        private static byte MaterialAlpha(double value)
        {
            return ClampByte(Math.Max(1.0, value));
        }

        private static Brush CreateMaterialBackground(string preset, int opacity, int tint)
        {
            double dark = MaterialDarkFactor(tint);

            if (string.Equals(preset, AppConfig.MaterialSolid, StringComparison.Ordinal))
            {
                double level = 70.0 * dark;
                byte alpha = MaterialAlpha(150.0 + (opacity / 100.0 * 105.0));
                return CreateBrush(Color.FromArgb(
                    alpha,
                    ClampByte(level),
                    ClampByte(level + 4.0),
                    ClampByte(level + 12.0)));
            }

            bool frosted = string.Equals(preset, AppConfig.MaterialFrosted, StringComparison.Ordinal);
            double scale = opacity / (double)AppConfig.DefaultMaterialOpacity;
            double highlight = frosted ? 118.0 : 72.0;
            double middle = frosted ? 96.0 : 28.0;
            double bottom = frosted ? 108.0 : 58.0;

            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new Point(0, 0);
            brush.EndPoint = new Point(1, 1);
            brush.GradientStops.Add(new GradientStop(
                Color.FromArgb(MaterialAlpha(highlight * scale), 255, 255, 255),
                0.0));
            brush.GradientStops.Add(new GradientStop(
                Color.FromArgb(
                    MaterialAlpha(middle * scale),
                    ClampByte(24 * dark),
                    ClampByte(32 * dark),
                    ClampByte(48 * dark)),
                0.48));
            brush.GradientStops.Add(new GradientStop(
                Color.FromArgb(
                    MaterialAlpha(bottom * scale),
                    ClampByte(112 * dark),
                    ClampByte(160 * dark),
                    ClampByte(222 * dark)),
                1.0));
            brush.Freeze();
            return brush;
        }

        private static Brush CreateMaterialBorderBrush(string preset, int border)
        {
            if (string.Equals(preset, AppConfig.MaterialSolid, StringComparison.Ordinal))
            {
                byte alpha = ClampByte(border / 100.0 * 255.0);
                return CreateBrush(Color.FromArgb(alpha, 255, 255, 255));
            }

            double scale = border / (double)AppConfig.DefaultMaterialBorder;
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new Point(0, 0);
            brush.EndPoint = new Point(1, 1);
            brush.GradientStops.Add(new GradientStop(
                Color.FromArgb(ClampByte(190 * scale), 255, 255, 255),
                0.0));
            brush.GradientStops.Add(new GradientStop(
                Color.FromArgb(ClampByte(72 * scale), 255, 255, 255),
                0.5));
            brush.GradientStops.Add(new GradientStop(
                Color.FromArgb(ClampByte(150 * scale), 190, 226, 255),
                1.0));
            brush.Freeze();
            return brush;
        }

        private static Effect CreateMaterialShadow(int shadow)
        {
            if (shadow <= 0)
            {
                return null;
            }

            DropShadowEffect effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 24,
                ShadowDepth = 0,
                Opacity = Math.Max(0.0, Math.Min(1.0, shadow / 100.0))
            };
            effect.Freeze();
            return effect;
        }

        private static LinearGradientBrush CreateGlassBrush()
        {
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new Point(0, 0);
            brush.EndPoint = new Point(1, 1);
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(72, 255, 255, 255), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(28, 24, 32, 48), 0.48));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(58, 112, 160, 222), 1.0));
            brush.Freeze();
            return brush;
        }

        private static LinearGradientBrush CreateGlassBorderBrush()
        {
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new Point(0, 0);
            brush.EndPoint = new Point(1, 1);
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(190, 255, 255, 255), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(72, 255, 255, 255), 0.5));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(150, 190, 226, 255), 1.0));
            brush.Freeze();
            return brush;
        }

        internal static Style CreateGlassScrollBarStyle()
        {
            string xaml = "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' " +
                "TargetType='{x:Type ScrollBar}'>" +
                "<Setter Property='Width' Value='9'/>" +
                "<Setter Property='MinWidth' Value='9'/>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='Focusable' Value='False'/>" +
                "<Setter Property='IsTabStop' Value='False'/>" +
                "<Setter Property='FocusVisualStyle' Value='{x:Null}'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type ScrollBar}'>" +
                "<Grid Background='Transparent'>" +
                "<Track x:Name='PART_Track' Orientation='{TemplateBinding Orientation}' " +
                "Value='{TemplateBinding Value}' Minimum='{TemplateBinding Minimum}' " +
                "Maximum='{TemplateBinding Maximum}' ViewportSize='{TemplateBinding ViewportSize}' " +
                "IsDirectionReversed='True'>" +
                "<Track.DecreaseRepeatButton>" +
                "<RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False' IsTabStop='False' FocusVisualStyle='{x:Null}'>" +
                "<RepeatButton.Template>" +
                "<ControlTemplate TargetType='{x:Type RepeatButton}'>" +
                "<Border Background='Transparent'/>" +
                "</ControlTemplate>" +
                "</RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.DecreaseRepeatButton>" +
                "<Track.Thumb>" +
                "<Thumb Focusable='False' IsTabStop='False' FocusVisualStyle='{x:Null}'>" +
                "<Thumb.Template>" +
                "<ControlTemplate TargetType='{x:Type Thumb}'>" +
                "<Border x:Name='ThumbBorder' Background='#24FFFFFF' BorderBrush='#5CFFFFFF' " +
                "BorderThickness='1' CornerRadius='4' Margin='1,0' Opacity='0.78'/>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='ThumbBorder' Property='Background' Value='#3CFFFFFF'/>" +
                "<Setter TargetName='ThumbBorder' Property='Opacity' Value='0.95'/>" +
                "</Trigger>" +
                "<Trigger Property='IsDragging' Value='True'>" +
                "<Setter TargetName='ThumbBorder' Property='Background' Value='#52FFFFFF'/>" +
                "<Setter TargetName='ThumbBorder' Property='Opacity' Value='1'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Thumb.Template>" +
                "</Thumb>" +
                "</Track.Thumb>" +
                "<Track.IncreaseRepeatButton>" +
                "<RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False' IsTabStop='False' FocusVisualStyle='{x:Null}'>" +
                "<RepeatButton.Template>" +
                "<ControlTemplate TargetType='{x:Type RepeatButton}'>" +
                "<Border Background='Transparent'/>" +
                "</ControlTemplate>" +
                "</RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.IncreaseRepeatButton>" +
                "</Track>" +
                "</Grid>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='Orientation' Value='Horizontal'>" +
                "<Setter Property='Width' Value='Auto'/>" +
                "<Setter Property='Height' Value='9'/>" +
                "<Setter TargetName='PART_Track' Property='IsDirectionReversed' Value='False'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>";

            return (Style)XamlReader.Parse(xaml);
        }
    }

    internal class DesktopItemControl : Border
    {
        private readonly DesktopItem _model;
        private readonly Action<DesktopItem> _openCallback;
        private readonly Action<DesktopItem> _removeCallback;
        private readonly Action<DesktopItem> _locateCallback;
        private readonly Action _itemsChangedCallback;
        private readonly Func<DesktopItem, bool> _restoreToDesktopCallback;
        private readonly Action<DesktopItem, string> _addToLaunchCallback;
        private readonly Func<List<RegionConfig>> _launchTargetsProvider;
        private readonly bool _showExtensions;
        private Action<DesktopItem> _moveOutOfGroupCallback;
        private Border _inner;
        private Point _dragStartPoint;
        private bool _leftButtonPressed;
        private bool _dragTriggeredInPress;
        private bool _oleDragRunning;
        private bool _oleFallbackArmed;
        private ContextMenu _lazyMenu;
        private bool _menuBuilt;
        private bool _menuWired;

        private static readonly SolidColorBrush GroupBoxBgBrush = CreateFrozenBrush(40, 255, 255, 255);
        private static readonly SolidColorBrush GroupBoxBorderBrush = CreateFrozenBrush(88, 255, 255, 255);
        private static readonly SolidColorBrush CountPillBgBrush = CreateFrozenBrush(220, 42, 128, 238);
        private static readonly SolidColorBrush HoverBgBrush = CreateFrozenBrush(42, 255, 255, 255);
        private static readonly SolidColorBrush MergeHighlightBgBrush = CreateFrozenBrush(56, 72, 148, 255);
        private static readonly SolidColorBrush MergeHighlightBorderBrush = CreateFrozenBrush(225, 110, 190, 255);
        private static readonly SolidColorBrush PlaceholderBgBrush = CreateFrozenBrush(26, 255, 255, 255);
        private static readonly SolidColorBrush PlaceholderBorderBrush = CreateFrozenBrush(92, 255, 255, 255);
        private static readonly SolidColorBrush DragCloneBgBrush = CreateFrozenBrush(40, 255, 255, 255);
        private static readonly ScaleTransform MergeHighlightScale = CreateFrozenScaleTransform(1.06, 1.06);

        private static SolidColorBrush CreateFrozenBrush(byte alpha, byte red, byte green, byte blue)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
            brush.Freeze();
            return brush;
        }

        private static ScaleTransform CreateFrozenScaleTransform(double scaleX, double scaleY)
        {
            ScaleTransform scale = new ScaleTransform(scaleX, scaleY);
            scale.Freeze();
            return scale;
        }

        public event Action InteractionStarted;
        public event Action InteractionEnded;
        public event Action<DesktopItemControl> GroupHoverEntered;
        public event Action<DesktopItemControl> GroupHoverLeft;

        internal void SetMoveOutOfGroupCallback(Action<DesktopItem> callback)
        {
            _moveOutOfGroupCallback = callback;
            _menuBuilt = false;
            if (_lazyMenu != null)
            {
                _lazyMenu.Items.Clear();
            }
        }

        public DesktopItem Model
        {
            get { return _model; }
        }

        public DesktopItemControl(
            DesktopItem model,
            Action<DesktopItem> openCallback,
            Action<DesktopItem> removeCallback,
            Action<DesktopItem> locateCallback,
            Action itemsChangedCallback,
            Func<DesktopItem, bool> restoreToDesktopCallback,
            Action<DesktopItem, string> addToLaunchCallback,
            Func<List<RegionConfig>> launchTargetsProvider,
            bool showExtensions)
        {
            _model = model;
            _openCallback = openCallback;
            _removeCallback = removeCallback;
            _locateCallback = locateCallback;
            _itemsChangedCallback = itemsChangedCallback;
            _restoreToDesktopCallback = restoreToDesktopCallback;
            _addToLaunchCallback = addToLaunchCallback;
            _launchTargetsProvider = launchTargetsProvider;
            _showExtensions = showExtensions;

            Width = 82;
            Height = 94;
            Margin = new Thickness(3);
            Padding = new Thickness(4);
            Background = Brushes.Transparent;
            BorderThickness = new Thickness(0);
            CornerRadius = new CornerRadius(8);
            Cursor = Cursors.Hand;
            ToolTip = _model.IsGroup ? null : GetDisplayName();
            _lazyMenu = new ContextMenu();
            _lazyMenu.StaysOpen = false;
            ContextMenu = _lazyMenu;
            ContextMenuOpening += Control_ContextMenuOpening;

            BuildUi();
            MouseEnter += Control_MouseEnter;
            MouseLeave += Control_MouseLeave;
            MouseLeftButtonDown += Control_MouseLeftButtonDown;
            MouseMove += Control_MouseMove;
            MouseLeftButtonUp += Control_MouseLeftButtonUp;
        }

        private void BuildUi()
        {
            _inner = new Border();
            _inner.CornerRadius = new CornerRadius(8);
            _inner.Background = Brushes.Transparent;
            _inner.Padding = new Thickness(4);

            Grid grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            if (_model.IsGroup && string.IsNullOrWhiteSpace(_model.IconPath))
            {
                Grid groupVisual = new Grid
                {
                    Width = 46,
                    Height = 46,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                Border groupBox = new Border
                {
                    CornerRadius = new CornerRadius(11),
                    Background = GroupBoxBgBrush,
                    BorderBrush = GroupBoxBorderBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(4)
                };

                System.Windows.Controls.Primitives.UniformGrid miniGrid =
                    new System.Windows.Controls.Primitives.UniformGrid
                    {
                        Rows = 2,
                        Columns = 2
                    };

                List<DesktopItem> children = _model.Children ?? new List<DesktopItem>();
                int previewCount = Math.Min(4, children.Count);
                for (int i = 0; i < previewCount; i++)
                {
                    DesktopItem child = children[i];
                    if (child == null)
                    {
                        continue;
                    }

                    Image miniIcon = new Image
                    {
                        Width = 16,
                        Height = 16,
                        Stretch = Stretch.Uniform,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        Source = IconHelper.GetIcon(child),
                        SnapsToDevicePixels = true
                    };
                    RenderOptions.SetBitmapScalingMode(miniIcon, BitmapScalingMode.HighQuality);
                    miniGrid.Children.Add(miniIcon);
                }

                groupBox.Child = miniGrid;
                groupVisual.Children.Add(groupBox);

                if (children.Count > 4)
                {
                    Border countPill = new Border
                    {
                        Background = CountPillBgBrush,
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(4, 0, 4, 0),
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 0, -2, -2)
                    };
                    countPill.Child = new TextBlock
                    {
                        Text = children.Count.ToString(),
                        FontSize = 9.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Brushes.White
                    };
                    groupVisual.Children.Add(countPill);
                }

                Grid.SetRow(groupVisual, 0);
                grid.Children.Add(groupVisual);
            }
            else
            {
                Image icon = new Image();
                icon.Width = 42;
                icon.Height = 42;
                icon.HorizontalAlignment = HorizontalAlignment.Center;
                icon.VerticalAlignment = VerticalAlignment.Center;
                icon.Stretch = Stretch.Uniform;
                icon.Source = IconHelper.GetIcon(_model);
                icon.SnapsToDevicePixels = true;
                Grid.SetRow(icon, 0);
                grid.Children.Add(icon);
            }

            if (_model != null && _model.HasCustomPosition)
            {
                Border pinDot = new Border
                {
                    Width = 7,
                    Height = 7,
                    CornerRadius = new CornerRadius(3.5),
                    Background = new SolidColorBrush(Color.FromArgb(220, 118, 208, 255)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(180, 14, 34, 62)),
                    BorderThickness = new Thickness(0.8),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 2, 4, 0),
                    IsHitTestVisible = false
                };
                Grid.SetRow(pinDot, 0);
                grid.Children.Add(pinDot);
            }

            TextBlock name = new TextBlock();
            name.Text = GetDisplayName();
            name.FontSize = 11;
            name.Foreground = Brushes.White;
            name.TextAlignment = TextAlignment.Center;
            name.TextWrapping = TextWrapping.Wrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.MaxHeight = 34;
            name.HorizontalAlignment = HorizontalAlignment.Stretch;
            name.VerticalAlignment = VerticalAlignment.Top;
            name.Margin = new Thickness(0, 1, 0, 0);
            Grid.SetRow(name, 1);
            grid.Children.Add(name);

            _inner.Child = grid;
            Child = _inner;
        }

        private void Control_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            EnsureMenuBuilt();
        }

        internal void EnsureMenuBuilt()
        {
            if (_lazyMenu == null)
            {
                return;
            }

            if (!_menuWired)
            {
                _menuWired = true;
                GlassTheme.ApplyContextMenuStyle(_lazyMenu);
                _lazyMenu.Opened += delegate { if (InteractionStarted != null) { InteractionStarted(); } };
                _lazyMenu.Closed += delegate { if (InteractionEnded != null) { InteractionEnded(); } };
            }

            if (_menuBuilt)
            {
                return;
            }

            _lazyMenu.Items.Clear();
            if (_model.IsGroup)
            {
                PopulateGroupMenu(_lazyMenu);
            }
            else
            {
                PopulateMenu(_lazyMenu);
            }
            _menuBuilt = true;
        }

        private void PopulateMenu(ContextMenu menu)
        {
            MenuItem restore = null;

            MenuItem open = new MenuItem { Header = "打开" };
            open.Click += Open_Click;
            menu.Items.Add(open);

            if (CanEditInNotepad())
            {
                MenuItem editInNotepad = new MenuItem { Header = "在记事本中编辑" };
                editInNotepad.Click += EditInNotepad_Click;
                menu.Items.Add(editInNotepad);
            }

            if (CanRunAsAdministrator())
            {
                MenuItem runAsAdmin = new MenuItem { Header = "以管理员身份运行" };
                runAsAdmin.Click += RunAsAdmin_Click;
                menu.Items.Add(runAsAdmin);
            }

            if (!IsShellItem())
            {
                MenuItem openLocation = new MenuItem { Header = "打开文件所在位置" };
                openLocation.Click += delegate
                {
                    if (_locateCallback != null)
                    {
                        _locateCallback(_model);
                    }
                };
                menu.Items.Add(openLocation);
            }

            MenuItem copyPath = new MenuItem { Header = "复制路径" };
            copyPath.Click += CopyPath_Click;
            menu.Items.Add(copyPath);

            menu.Items.Add(new Separator());

            if (!IsShellItem())
            {
                MenuItem rename = new MenuItem { Header = "重命名" };
                rename.Click += RenameItem_Click;
                menu.Items.Add(rename);

                MenuItem customizeIcon = new MenuItem { Header = "自定义图标..." };
                customizeIcon.Click += CustomizeIcon_Click;
                menu.Items.Add(customizeIcon);

                MenuItem properties = new MenuItem { Header = "属性" };
                properties.Click += Properties_Click;
                menu.Items.Add(properties);

                MenuItem recycle = new MenuItem { Header = "删除（回收站）" };
                recycle.Click += DeleteToRecycleBin_Click;
                menu.Items.Add(recycle);

                if (RegionControl.IsExternalDesktopReference(_model))
                {
                    restore = new MenuItem { Header = "放回桌面" };
                    restore.Click += RestoreToDesktop_Click;
                }
                else
                {
                    restore = new MenuItem { Header = "放回源路径" };
                    restore.Click += ReturnToSource_Click;
                }
            }

            if (_addToLaunchCallback != null)
            {
                menu.Items.Add(new Separator());
                MenuItem addToLaunch = new MenuItem { Header = "加入一键启动" };
                addToLaunch.SubmenuOpened += delegate { RefreshLaunchTargets(addToLaunch); };
                menu.Opened += delegate { RefreshLaunchTargets(addToLaunch); };
                menu.Items.Add(addToLaunch);
            }

            if (restore != null)
            {
                menu.Items.Add(new Separator());
                menu.Items.Add(restore);
            }

            if (_moveOutOfGroupCallback != null)
            {
                menu.Items.Add(new Separator());
                MenuItem moveOut = new MenuItem { Header = "移出分组（放回分区）" };
                moveOut.Click += delegate { _moveOutOfGroupCallback(_model); };
                menu.Items.Add(moveOut);
            }
            else
            {
                menu.Items.Add(new Separator());
                MenuItem moveToGroup = new MenuItem { Header = "移入分组" };
                Action populate = delegate
                {
                    RegionControl owner = FindAncestor<RegionControl>();
                    if (owner != null)
                    {
                        owner.PopulateMoveToGroupMenu(moveToGroup, _model);
                    }
                };
                moveToGroup.SubmenuOpened += delegate { populate(); };
                menu.Opened += delegate { populate(); };
                menu.Items.Add(moveToGroup);

                AddPinToggleMenuItem(menu);
            }
        }

        private void AddPinToggleMenuItem(ContextMenu menu)
        {
            if (_model == null)
            {
                return;
            }

            MenuItem pinToggle = new MenuItem
            {
                Header = _model.HasCustomPosition
                    ? "取消固定位置（恢复自动排序）"
                    : "固定到当前位置"
            };
            pinToggle.Click += delegate
            {
                RegionControl owner = FindAncestor<RegionControl>();
                if (owner == null)
                {
                    return;
                }

                if (_model.HasCustomPosition)
                {
                    owner.ClearItemCustomPosition(_model);
                }
                else
                {
                    owner.PinItemAtCurrentPosition(_model);
                }
            };
            menu.Items.Add(pinToggle);
        }

        private void PopulateGroupMenu(ContextMenu menu)
        {
            MenuItem open = new MenuItem { Header = "打开分组" };
            open.Click += Open_Click;
            menu.Items.Add(open);

            MenuItem rename = new MenuItem { Header = "重命名分组" };
            rename.Click += RenameGroup_Click;
            menu.Items.Add(rename);

            MenuItem customizeIcon = new MenuItem { Header = "自定义图标..." };
            customizeIcon.Click += CustomizeIcon_Click;
            menu.Items.Add(customizeIcon);

            menu.Items.Add(new Separator());

            if (_model.Children != null && _model.Children.Count > 0)
            {
                MenuItem dissolve = new MenuItem { Header = "解散分组（释放图标到分区）" };
                dissolve.Click += delegate
                {
                    RegionControl owner = FindAncestor<RegionControl>();
                    if (owner != null)
                    {
                        owner.DissolveGroup(_model);
                    }
                };
                menu.Items.Add(dissolve);

                MenuItem restoreAll = new MenuItem { Header = "全部放回桌面" };
                restoreAll.Click += delegate
                {
                    RegionControl owner = FindAncestor<RegionControl>();
                    if (owner != null)
                    {
                        owner.RestoreGroupItemsToDesktop(_model);
                    }
                };
                menu.Items.Add(restoreAll);
            }
            else
            {
                MenuItem deleteEmpty = new MenuItem { Header = "删除空分组" };
                deleteEmpty.Click += delegate
                {
                    RegionControl owner = FindAncestor<RegionControl>();
                    if (owner != null)
                    {
                        owner.RemoveEmptyGroup(_model);
                    }
                };
                menu.Items.Add(deleteEmpty);
            }

            menu.Items.Add(new Separator());
            AddPinToggleMenuItem(menu);
        }

        private void RenameGroup_Click(object sender, RoutedEventArgs e)
        {
            if (!_model.IsGroup)
            {
                return;
            }

            GlassPromptWindow dialog = new GlassPromptWindow(
                "重命名分组",
                new GlassPromptField
                {
                    Label = "分组名称",
                    Value = GetDisplayName()
                });
            Window owner = Window.GetWindow(this);
            if (owner != null)
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }

            RegionControl ownerRegion = FindAncestor<RegionControl>();
            if (ownerRegion != null)
            {
                ownerRegion.BeginModalDialog();
            }

            bool? dialogResult;
            try
            {
                dialogResult = dialog.ShowDialog();
            }
            finally
            {
                if (ownerRegion != null)
                {
                    ownerRegion.EndModalDialog();
                }
            }

            if (dialogResult != true)
            {
                return;
            }

            string[] values = dialog.GetValues();
            string nextName = values.Length > 0 ? (values[0] ?? "").Trim() : "";
            if (string.IsNullOrEmpty(nextName) ||
                string.Equals(nextName, _model.Name, StringComparison.Ordinal))
            {
                return;
            }

            _model.Name = nextName;
            if (_itemsChangedCallback != null)
            {
                _itemsChangedCallback();
            }
        }

        private void RefreshLaunchTargets(MenuItem parent)
        {
            parent.Items.Clear();
            if (_launchTargetsProvider == null)
            {
                parent.IsEnabled = false;
                return;
            }

            List<RegionConfig> regions = _launchTargetsProvider();
            if (regions == null || regions.Count == 0)
            {
                MenuItem empty = new MenuItem { Header = "暂无可用分区" };
                empty.IsEnabled = false;
                parent.Items.Add(empty);
                parent.IsEnabled = true;
                return;
            }

            parent.IsEnabled = true;
            for (int i = 0; i < regions.Count; i++)
            {
                RegionConfig region = regions[i];
                MenuItem option = new MenuItem
                {
                    Header = region == null || string.IsNullOrEmpty(region.Name)
                        ? "新分区"
                        : region.Name,
                    Tag = region == null ? null : region.Id
                };
                option.Click += AddToLaunchTarget_Click;
                parent.Items.Add(option);
            }
        }

        private void AddToLaunchTarget_Click(object sender, RoutedEventArgs e)
        {
            if (_addToLaunchCallback == null)
            {
                return;
            }

            MenuItem option = sender as MenuItem;
            string regionId = option == null ? null : option.Tag as string;
            _addToLaunchCallback(_model, regionId);
        }

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            if (_openCallback != null)
            {
                _openCallback(_model);
            }
        }

        private void RunAsAdmin_Click(object sender, RoutedEventArgs e)
        {
            if (IsShellItem())
            {
                return;
            }

            try
            {
                ProcessStartInfo startInfo = AppController.CreateLaunchStartInfo(_model.Path);
                Process.Start(AppController.CreateElevatedStartInfo(startInfo));
            }
            catch (Exception ex)
            {
                if (AppController.IsElevationCancelled(ex))
                {
                    return;
                }

                ShowError("无法以管理员身份运行", ex);
            }
        }

        private void Locate_Click(object sender, RoutedEventArgs e)
        {
            if (_locateCallback != null)
            {
                _locateCallback(_model);
            }
        }

        private void CopyPath_Click(object sender, RoutedEventArgs e)
        {
            TrySetClipboardText(_model.Path ?? "");
        }

        private void EditInNotepad_Click(object sender, RoutedEventArgs e)
        {
            string target = GetTextEditTarget();
            if (!CanEditInNotepad() || string.IsNullOrEmpty(target))
            {
                return;
            }

            try
            {
                string notepad = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.System),
                    "notepad.exe");
                ProcessStartInfo startInfo = new ProcessStartInfo();
                startInfo.FileName = notepad;
                startInfo.Arguments = "\"" + target + "\"";
                startInfo.UseShellExecute = false;
                Process.Start(startInfo);
            }
            catch (Exception ex)
            {
                ShowError("无法在记事本中打开", ex);
            }
        }

        private static bool TrySetClipboardText(string value)
        {
            try
            {
                System.Windows.Forms.Clipboard.SetDataObject(value, true, 10, 100);
                return true;
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                return false;
            }
            catch
            {
                return false;
            }
        }

        private void RenameItem_Click(object sender, RoutedEventArgs e)
        {
            if (IsShellItem() ||
                (!File.Exists(_model.Path) && !Directory.Exists(_model.Path)))
            {
                return;
            }

            string oldName = GetDisplayName();

            GlassPromptWindow dialog = new GlassPromptWindow(
                "重命名",
                new GlassPromptField { Label = "名称", Value = oldName },
                new GlassPromptField
                {
                    Label = "自定义图标路径（留空保持现状）",
                    Value = "",
                    IsIconPath = true
                });
            Window owner = Window.GetWindow(this);
            if (owner != null)
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }

            RegionControl ownerRegion = FindAncestor<RegionControl>();
            GroupFolderWindow ownerGroup = owner as GroupFolderWindow;
            bool? dialogResult;
            if (ownerRegion != null)
            {
                ownerRegion.BeginModalDialog();
            }
            if (ownerGroup != null)
            {
                ownerGroup.BeginModalDialog();
            }
            try
            {
                dialogResult = dialog.ShowDialog();
            }
            finally
            {
                if (ownerGroup != null)
                {
                    ownerGroup.EndModalDialog();
                }
                if (ownerRegion != null)
                {
                    ownerRegion.EndModalDialog();
                }
            }

            if (dialogResult != true)
            {
                return;
            }

            string[] values = dialog.GetValues();
            string value = values.Length > 0 ? values[0] : oldName;
            string iconPath = values.Length > 1 ? values[1] : "";
            bool changed = false;

            if (!string.IsNullOrWhiteSpace(iconPath))
            {
                if (!File.Exists(iconPath))
                {
                    MessageBox.Show(
                        "自定义图标文件不存在，已保持原图标不变。",
                        "GhostDesk",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
                else
                {
                    _model.IconPath = iconPath;
                    changed = true;
                }
            }

            string newName = string.IsNullOrWhiteSpace(value) ? oldName : value.Trim();
            string oldFileName = Path.GetFileName(_model.Path);
            string newFileName = ResolveRenameFileName(newName, oldFileName);
            if (string.IsNullOrWhiteSpace(newFileName) ||
                newFileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                MessageBox.Show(
                    "名称包含非法字符，请重新输入。",
                    "GhostDesk",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            string directory = Path.GetDirectoryName(_model.Path);
            if (string.IsNullOrEmpty(directory))
            {
                MessageBox.Show(
                    "无法确定文件所在目录。",
                    "GhostDesk",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            string oldPath = _model.Path;
            string newPath = Path.Combine(directory, newFileName);
            bool pathChanged = !string.Equals(
                oldPath,
                newPath,
                StringComparison.OrdinalIgnoreCase);

            if (pathChanged)
            {
                if (File.Exists(newPath) || Directory.Exists(newPath))
                {
                    MessageBox.Show(
                        "目标名称已存在，请换一个名称。",
                        "GhostDesk",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                try
                {
                    if (Directory.Exists(oldPath))
                    {
                        Directory.Move(oldPath, newPath);
                    }
                    else
                    {
                        File.Move(oldPath, newPath);
                    }

                    _model.Path = newPath;
                    _model.Name = GetModelNameForPath(newPath);
                    changed = true;

                    if (ownerRegion != null)
                    {
                        ownerRegion.NotifyItemPathRenamed(oldPath, newPath, _model.Name);
                    }
                    else if (ownerGroup != null)
                    {
                        ownerGroup.NotifyChildPathRenamed(oldPath, newPath, _model.Name);
                    }
                }
                catch (Exception ex)
                {
                    ShowError("重命名失败", ex);
                    return;
                }
            }

            if (changed && _itemsChangedCallback != null)
            {
                _itemsChangedCallback();
            }
        }

        private void Properties_Click(object sender, RoutedEventArgs e)
        {
            if (IsShellItem())
            {
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo(_model.Path)
                {
                    UseShellExecute = true,
                    Verb = "properties"
                });
            }
            catch
            {
                try
                {
                    if (_locateCallback != null)
                    {
                        _locateCallback(_model);
                    }
                }
                catch
                {
                }
            }
        }

        private void CustomizeIcon_Click(object sender, RoutedEventArgs e)
        {
            if (IsShellItem() && !_model.IsGroup)
            {
                return;
            }

            GlassPromptWindow dialog = new GlassPromptWindow(
                "自定义图标",
                new GlassPromptField
                {
                    Label = _model.IsGroup
                        ? "自定义图标路径（留空恢复四宫格缩略图）"
                        : "自定义图标路径（留空保持现状）",
                    Value = "",
                    IsIconPath = true
                });
            Window owner = Window.GetWindow(this);
            if (owner != null)
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }

            RegionControl ownerRegion = FindAncestor<RegionControl>();
            GroupFolderWindow ownerGroup = owner as GroupFolderWindow;
            bool? dialogResult;
            if (ownerRegion != null)
            {
                ownerRegion.BeginModalDialog();
            }
            if (ownerGroup != null)
            {
                ownerGroup.BeginModalDialog();
            }
            try
            {
                dialogResult = dialog.ShowDialog();
            }
            finally
            {
                if (ownerGroup != null)
                {
                    ownerGroup.EndModalDialog();
                }
                if (ownerRegion != null)
                {
                    ownerRegion.EndModalDialog();
                }
            }

            if (dialogResult != true)
            {
                return;
            }

            string[] values = dialog.GetValues();
            string iconPath = values.Length > 0 ? values[0] : "";
            if (_model.IsGroup && string.IsNullOrWhiteSpace(iconPath))
            {
                _model.IconPath = "";
                if (_itemsChangedCallback != null)
                {
                    _itemsChangedCallback();
                }
                return;
            }

            if (string.IsNullOrWhiteSpace(iconPath) || !File.Exists(iconPath))
            {
                return;
            }

            _model.IconPath = iconPath;
            if (_itemsChangedCallback != null)
            {
                _itemsChangedCallback();
            }
        }

        private void CopyItem_Click(object sender, RoutedEventArgs e)
        {
            if (IsShellItem())
            {
                return;
            }

            try
            {
                StringCollection files = new StringCollection();
                files.Add(_model.Path);
                System.Windows.Clipboard.SetFileDropList(files);
            }
            catch (Exception ex)
            {
                ShowError("复制失败", ex);
            }
        }

        private void RestoreToDesktop_Click(object sender, RoutedEventArgs e)
        {
            if (IsShellItem() ||
                (!File.Exists(_model.Path) && !Directory.Exists(_model.Path)))
            {
                return;
            }

            ContextMenu menu = ContextMenu;
            if (menu != null && menu.IsOpen)
            {
                menu.IsOpen = false;
            }

            if (_restoreToDesktopCallback != null)
            {
                _restoreToDesktopCallback(_model);
            }
        }

        private void ReturnToSource_Click(object sender, RoutedEventArgs e)
        {
            if (IsShellItem() || string.IsNullOrEmpty(_model.Path))
            {
                return;
            }

            try
            {
                string path = _model.Path;
                string original = _model.OriginalPath;

                // 我们代为创建的快捷方式：删掉这份快捷方式；原始文件/文件夹一律不动
                if (!string.IsNullOrEmpty(original) &&
                    path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(path))
                {
                    string target = ItemStorage.ReadShortcutTarget(path);
                    if (string.Equals(
                            target,
                            original,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(path);
                    }
                }

                // 若隐藏属性是我们加的，且收纳前并非原本隐藏，恢复它
                if (_model.HiddenByGhostDesk &&
                    _model.HiddenBeforeGhostDesk != true &&
                    !string.IsNullOrEmpty(original) &&
                    (File.Exists(original) || Directory.Exists(original)))
                {
                    StorageSafety.ClearHiddenAttribute(original);
                }
            }
            catch (Exception ex)
            {
                ShowError("放回源路径失败", ex);
                return;
            }

            if (_removeCallback != null)
            {
                _removeCallback(_model);
            }
        }

        private void DeleteToRecycleBin_Click(object sender, RoutedEventArgs e)
        {
            if (IsShellItem() ||
                (!File.Exists(_model.Path) && !Directory.Exists(_model.Path)))
            {
                return;
            }

            // 安全护栏：桌面以外的原始文件/文件夹只移除引用，绝不删源文件。
            // 只有桌面上的收纳项、以及我们代建的快捷方式才真正删除。
            bool onDesktop = StorageSafety.IsOnUserDesktop(_model.Path) ||
                StorageSafety.IsOnPublicDesktop(_model.Path);
            bool createdByUs = !string.IsNullOrEmpty(_model.OriginalPath);
            if (!onDesktop && !createdByUs)
            {
                if (_removeCallback != null)
                {
                    _removeCallback(_model);
                }

                return;
            }

            // 桌面收纳项由 GhostDesk 加过隐藏属性时，送入回收站前先清除 Hidden 属性，
            // 否则用户在回收站点击「还原」后回到桌面的文件仍处于隐藏不可见状态。
            bool clearedHiddenBeforeRecycle = false;
            if (onDesktop &&
                _model.HiddenByGhostDesk &&
                _model.HiddenBeforeGhostDesk != true)
            {
                clearedHiddenBeforeRecycle = StorageSafety.ClearHiddenAttribute(_model.Path);
            }

            try
            {
                if (Directory.Exists(_model.Path))
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(
                        _model.Path,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }
                else
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                        _model.Path,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }

                if (_removeCallback != null)
                {
                    _removeCallback(_model);
                }
            }
            catch (Exception ex)
            {
                // 若删除被取消或失败且原路径仍在，重新按收纳状态压回隐藏属性
                if (clearedHiddenBeforeRecycle &&
                    (File.Exists(_model.Path) || Directory.Exists(_model.Path)))
                {
                    string ignoreReason;
                    StorageSafety.SetHiddenAttribute(_model.Path, false, out ignoreReason);
                }

                ShowError("删除失败", ex);
            }
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            if (_removeCallback != null)
            {
                _removeCallback(_model);
            }
        }

        private void Control_MouseEnter(object sender, MouseEventArgs e)
        {
            RegionControl owner = FindAncestor<RegionControl>();
            if (owner != null && owner.IsInternalDragActive)
            {
                return;
            }

            _inner.Background = HoverBgBrush;
            if (_model != null && _model.IsGroup && GroupHoverEntered != null)
            {
                GroupHoverEntered(this);
            }
        }

        private void Control_MouseLeave(object sender, MouseEventArgs e)
        {
            _inner.Background = Brushes.Transparent;
            if (_model != null && _model.IsGroup && GroupHoverLeft != null)
            {
                GroupHoverLeft(this);
            }
        }

        private void Control_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragStartPoint = GetCursorScreenPoint();
            _leftButtonPressed = true;
            _dragTriggeredInPress = false;
            CaptureMouse();

            if (!_model.IsGroup && e.ClickCount == 2 && _openCallback != null)
            {
                _openCallback(_model);
                e.Handled = true;
            }
        }

        private void Control_MouseMove(object sender, MouseEventArgs e)
        {
            RegionControl owner = FindAncestor<RegionControl>();
            if (_oleFallbackArmed)
            {
                return;
            }

            if (!_leftButtonPressed || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            Point position = GetCursorScreenPoint();
            double deltaX = Math.Abs(position.X - _dragStartPoint.X);
            double deltaY = Math.Abs(position.Y - _dragStartPoint.Y);
            if (deltaX <= SystemParameters.MinimumHorizontalDragDistance &&
                deltaY <= SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            if (owner == null)
            {
                return;
            }

            if (IsShellItem() && !_model.IsGroup)
            {
                return;
            }

            if (!IsMouseCaptured)
            {
                CaptureMouse();
            }

            _dragTriggeredInPress = true;
            e.Handled = true;
            owner.BeginInternalDrag(this, owner.PointToDragLayer(position));
        }

        internal void SetMergeTargetHighlight(bool active)
        {
            if (active)
            {
                Background = MergeHighlightBgBrush;
                BorderBrush = MergeHighlightBorderBrush;
                BorderThickness = new Thickness(1.5);
                if (_inner != null)
                {
                    _inner.RenderTransformOrigin = new Point(0.5, 0.5);
                    _inner.RenderTransform = MergeHighlightScale;
                }
            }
            else
            {
                Background = Brushes.Transparent;
                BorderBrush = null;
                BorderThickness = new Thickness(0);
                if (_inner != null)
                {
                    _inner.RenderTransform = null;
                }
            }
        }

        internal void SetDragPlaceholderState(bool active)
        {
            if (active)
            {
                if (_inner != null)
                {
                    _inner.Opacity = 0.0;
                    _inner.Background = Brushes.Transparent;
                }

                Background = PlaceholderBgBrush;
                BorderBrush = PlaceholderBorderBrush;
                BorderThickness = new Thickness(1);
            }
            else
            {
                if (_inner != null)
                {
                    _inner.Opacity = 1.0;
                    _inner.Background = Brushes.Transparent;
                }

                Background = Brushes.Transparent;
                BorderBrush = null;
                BorderThickness = new Thickness(0);
            }
        }

        public DesktopItemControl CreateDragClone()
        {
            DesktopItemControl clone = new DesktopItemControl(
                _model,
                _openCallback,
                _removeCallback,
                _locateCallback,
                _itemsChangedCallback,
                _restoreToDesktopCallback,
                _addToLaunchCallback,
                _launchTargetsProvider,
                _showExtensions);
            clone.ToolTip = null;
            clone.ContextMenu = null;
            clone.Margin = new Thickness(0);
            clone.Background = DragCloneBgBrush;
            return clone;
        }

        public void ReleaseMouseCaptureForDrag()
        {
            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
            }
        }

        public void ArmOleFallback()
        {
            _oleFallbackArmed = true;
        }

        public void ClearOleFallback()
        {
            _oleFallbackArmed = false;
        }

        public void StartOleDrag()
        {
            _oleFallbackArmed = false;
            if (IsShellItem() || _oleDragRunning)
            {
                return;
            }

            ReleaseMouseCapture();
            _oleDragRunning = true;
            bool restoreHidden = false;
            bool restoreSystem = false;
            DataObject data = new DataObject();
            RegionControl.ItemDragPayload payload = new RegionControl.ItemDragPayload
            {
                Item = _model,
                Source = FindAncestor<RegionControl>(),
                Control = this
            };
            data.SetData(RegionControl.ItemDragFormat, payload);
            if (ItemStorage.IsManagedPath(_model.Path) &&
                (File.Exists(_model.Path) || Directory.Exists(_model.Path)))
            {
                try
                {
                    FileAttributes attributes = File.GetAttributes(_model.Path);
                    restoreHidden =
                        (attributes & FileAttributes.Hidden) == FileAttributes.Hidden;
                    restoreSystem =
                        (attributes & FileAttributes.System) == FileAttributes.System;
                }
                catch
                {
                    restoreHidden = false;
                    restoreSystem = false;
                }

                // 拖到桌面前先摘掉 HIDDEN/SYSTEM，否则外壳移动后会留下一个看不见的桌面文件
                ItemStorage.ClearHiddenSystemAttributes(_model.Path);
                StringCollection files = new StringCollection();
                files.Add(_model.Path);
                data.SetFileDropList(files);
            }

            bool escapePressed = false;
            QueryContinueDragEventHandler continueDrag = delegate(
                object sender,
                QueryContinueDragEventArgs e)
            {
                if (e.EscapePressed)
                {
                    escapePressed = true;
                }
            };
            QueryContinueDrag += continueDrag;
            try
            {
                if (InteractionStarted != null)
                {
                    InteractionStarted();
                }

                DragDropEffects effect = DragDrop.DoDragDrop(
                    this,
                    data,
                    DragDropEffects.Move | DragDropEffects.Copy);

                if (payload.Dropped)
                {
                    return;
                }

                RegionControl dropOwner = payload.Source ?? FindAncestor<RegionControl>();
                bool outside = dropOwner == null ||
                    !dropOwner.ContainsScreenPoint(GetCursorScreenPoint());
                if (RegionControl.ShouldRemoveItemAfterExternalDrop(
                        _model,
                        effect,
                        escapePressed,
                        payload.Dropped,
                        outside,
                        dropOwner != null
                            ? dropOwner.IsCursorOverDesktopTarget()
                            : RegionControl.IsCursorOverDesktop(),
                        ItemStorage.WasExternalMoveCommitted(_model)))
                {
                    if (_removeCallback != null)
                    {
                        _removeCallback(_model);
                    }
                }
            }
            finally
            {
                QueryContinueDrag -= continueDrag;
                _oleDragRunning = false;
                if (restoreHidden &&
                    (File.Exists(_model.Path) || Directory.Exists(_model.Path)))
                {
                    string reason;
                    StorageSafety.SetHiddenAttribute(
                        _model.Path,
                        restoreSystem,
                        out reason);
                }
                if (InteractionEnded != null)
                {
                    InteractionEnded();
                }
            }
        }

        private Point GetCursorScreenPoint()
        {
            System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
            return new Point(cursor.X, cursor.Y);
        }

        private void Control_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            bool wasPressed = _leftButtonPressed;
            bool dragTriggered = _dragTriggeredInPress;
            _leftButtonPressed = false;
            _dragTriggeredInPress = false;
            _oleFallbackArmed = false;

            RegionControl owner = FindAncestor<RegionControl>();
            if (owner != null && owner.IsInternalDragActive)
            {
                owner.CompleteInternalDrag(GetCursorScreenPoint());
                e.Handled = true;
            }

            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
            }

            if (wasPressed && !dragTriggered && _model.IsGroup && _openCallback != null)
            {
                _openCallback(_model);
                e.Handled = true;
            }
        }

        private bool IsShellItem()
        {
            return _model.IsGroup ||
                   string.IsNullOrEmpty(_model.Path) ||
                   _model.Path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase);
        }

        private T FindAncestor<T>() where T : DependencyObject
        {
            DependencyObject current = this;
            while (current != null)
            {
                T target = current as T;
                if (target != null)
                {
                    return target;
                }

                current = VisualTreeHelper.GetParent(current);
            }

            return null;
        }

        private static readonly string[] TextEditExtensions = new string[]
        {
            ".txt", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".wsf",
            ".reg", ".inf", ".ini", ".cfg", ".conf", ".config", ".properties",
            ".log", ".md", ".markdown", ".rst", ".tex", ".json", ".jsonc",
            ".xml", ".xsd", ".xsl", ".yml", ".yaml", ".toml", ".csv", ".tsv",
            ".html", ".htm", ".xhtml", ".css", ".scss", ".less",
            ".js", ".mjs", ".cjs", ".ts", ".jsx", ".tsx", ".vue",
            ".sql", ".py", ".java", ".c", ".cc", ".cpp", ".h", ".hpp", ".cs",
            ".sh", ".bash", ".zsh", ".ahk", ".lua", ".rb", ".php", ".go", ".rs",
            ".srt", ".ass", ".ssa", ".nfo", ".diff", ".patch"
        };

        /// <summary>真正要交给记事本编辑的文件：快捷方式（分区外的项）解到目标文件。</summary>
        private string GetTextEditTarget()
        {
            if (IsShellItem() ||
                string.IsNullOrEmpty(_model.Path) ||
                !File.Exists(_model.Path))
            {
                return null;
            }

            string path = _model.Path;
            if (IsShortcutPath(path))
            {
                string target = ResolveShortcutTargetPath(path);
                if (string.IsNullOrEmpty(target) || !File.Exists(target))
                {
                    return null;
                }

                path = target;
            }

            return path;
        }

        private static readonly HashSet<string> BinaryFileExtensions =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".exe", ".dll", ".msi", ".cab", ".sys", ".com", ".lnk", ".url",
                ".zip", ".rar", ".7z", ".gz", ".tar", ".iso",
                ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
                ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".ico", ".webp", ".psd",
                ".mp3", ".wav", ".flac", ".aac", ".ogg",
                ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv",
                ".ttf", ".otf", ".woff", ".woff2",
                ".db", ".sqlite", ".bin", ".dat", ".pak"
            };

        internal static bool IsKnownBinaryExtension(string path)
        {
            string extension = Path.GetExtension(path);
            return !string.IsNullOrEmpty(extension) && BinaryFileExtensions.Contains(extension);
        }

        private bool CanEditInNotepad()
        {
            string path = GetTextEditTarget();
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            return HasShellEditVerb(path) ||
                HasTextFileExtension(path) ||
                (!IsKnownBinaryExtension(path) && LooksLikeTextFile(path));
        }

        private static bool HasTextFileExtension(string path)
        {
            string extension = Path.GetExtension(path);
            if (string.IsNullOrEmpty(extension))
            {
                return false;
            }

            for (int i = 0; i < TextEditExtensions.Length; i++)
            {
                if (string.Equals(
                        TextEditExtensions[i],
                        extension,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasShellEditVerb(string path)
        {
            uint commandLength = 0;
            AssocQueryString(
                0,
                1,
                path,
                "edit",
                null,
                ref commandLength);

            if (commandLength == 0)
            {
                return false;
            }

            StringBuilder command = new StringBuilder((int)commandLength);
            return AssocQueryString(
                0,
                1,
                path,
                "edit",
                command,
                ref commandLength) == 0;
        }

        private static bool LooksLikeTextFile(string path)
        {
            try
            {
                using (FileStream stream = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                {
                    byte[] buffer = new byte[4096];
                    int count = stream.Read(buffer, 0, buffer.Length);
                    for (int i = 0; i < count; i++)
                    {
                        byte value = buffer[i];
                        if (value == 0 ||
                            value < 0x20 && value != 0x09 && value != 0x0A && value != 0x0D)
                        {
                            return false;
                        }
                    }
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int AssocQueryString(
            uint flags,
            int str,
            string assoc,
            string extra,
            StringBuilder output,
            ref uint outputSize);

        private bool CanRunAsAdministrator()
        {
            if (IsShellItem())
            {
                return false;
            }

            string extension = Path.GetExtension(_model.Path);
            if (string.IsNullOrEmpty(extension))
            {
                return false;
            }

            extension = extension.ToLowerInvariant();
            return extension == ".exe" ||
                   extension == ".lnk" ||
                   extension == ".bat" ||
                   extension == ".cmd" ||
                   extension == ".msi" ||
                   extension == ".com";
        }

        private string GetDisplayName()
        {
            if (_model.IsGroup)
            {
                return string.IsNullOrWhiteSpace(_model.Name) ? "新分组" : _model.Name.Trim();
            }

            if (IsShellItem())
            {
                return _model.Name ?? "";
            }

            string type = _model.Type ?? "";
            string path = _model.Path ?? "";
            if (string.Equals(type, "folder", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFileName(path.TrimEnd('\\'));
            }

            if (string.Equals(type, "shortcut", StringComparison.OrdinalIgnoreCase))
            {
                string name = string.IsNullOrWhiteSpace(_model.Name)
                    ? Path.GetFileNameWithoutExtension(path)
                    : _model.Name.Trim();
                return name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    ? name.Substring(0, name.Length - 4)
                    : name;
            }

            if (_showExtensions)
            {
                return Path.GetFileName(path);
            }

            return Path.GetFileNameWithoutExtension(path);
        }

        private string ResolveRenameFileName(string newName, string oldFileName)
        {
            return ResolveRenameFileName(_model.Type ?? "", _showExtensions, newName, oldFileName);
        }

        internal static string ResolveRenameFileName(
            string type,
            bool showExtensions,
            string newName,
            string oldFileName)
        {
            string oldExtension = Path.GetExtension(oldFileName);

            if (string.Equals(type, "shortcut", StringComparison.OrdinalIgnoreCase))
            {
                if (newName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    return newName;
                }

                return newName + ".lnk";
            }

            if (!string.Equals(type, "file", StringComparison.OrdinalIgnoreCase))
            {
                return newName;
            }

            if (!showExtensions &&
                !string.IsNullOrEmpty(oldExtension) &&
                !newName.EndsWith(oldExtension, StringComparison.OrdinalIgnoreCase))
            {
                return newName + oldExtension;
            }

            return newName;
        }

        private string GetModelNameForPath(string path)
        {
            if (Directory.Exists(path))
            {
                return Path.GetFileName(path.TrimEnd('\\'));
            }

            if (string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFileNameWithoutExtension(path);
            }

            return Path.GetFileName(path);
        }

        private string DisplayNameForPath(string path)
        {
            if (string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFileNameWithoutExtension(path);
            }

            return Path.GetFileName(path);
        }

        internal static bool IsShortcutPath(string path)
        {
            return !string.IsNullOrEmpty(path) &&
                string.Equals(
                    Path.GetExtension(path),
                    ".lnk",
                    StringComparison.OrdinalIgnoreCase);
        }

        internal static string ResolveShortcutTargetPath(string path)
        {
            if (!IsShortcutPath(path))
            {
                return path;
            }

            string target = ReadWindowsShortcutTarget(path);
            if (string.IsNullOrWhiteSpace(target))
            {
                return path;
            }

            target = Environment.ExpandEnvironmentVariables(target.Trim().Trim('"'));
            try
            {
                string fullPath = Path.GetFullPath(target);
                if (File.Exists(fullPath) || Directory.Exists(fullPath))
                {
                    return fullPath;
                }
            }
            catch
            {
            }

            return target;
        }

        private static string ReadWindowsShortcutTarget(string shortcutPath)
        {
            return ReadWindowsShortcutProperty(shortcutPath, "TargetPath") as string;
        }

        internal static object ReadWindowsShortcutProperty(
            string shortcutPath,
            string propertyName)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                return null;
            }

            object shell = null;
            object shortcut = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutPath });
                object target = shortcut.GetType().InvokeMember(
                    propertyName,
                    BindingFlags.GetProperty,
                    null,
                    shortcut,
                    null);
                return target;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (shortcut != null && Marshal.IsComObject(shortcut))
                {
                    Marshal.ReleaseComObject(shortcut);
                }
                if (shell != null && Marshal.IsComObject(shell))
                {
                    Marshal.ReleaseComObject(shell);
                }
            }
        }

        private void ShowError(string title, Exception ex)
        {
            System.Windows.MessageBox.Show(
                title + "：\n" + ex.Message,
                "GhostDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    internal sealed class RegionItemsPanel : Panel
    {
        internal const double CellWidth = 88.0;
        internal const double CellHeight = 100.0;

        private readonly RegionConfig _region;

        public RegionItemsPanel(RegionConfig region)
        {
            _region = region;
        }

        private static long PackCellKey(int col, int row)
        {
            return (((long)row) << 32) | (uint)col;
        }

        private static void FindNearestFreeGridCell(
            int targetCol,
            int targetRow,
            int columns,
            HashSet<long> occupied,
            out int freeCol,
            out int freeRow)
        {
            int cols = Math.Max(1, columns);
            int clampedCol = Math.Max(0, Math.Min(cols - 1, targetCol));
            int clampedRow = Math.Max(0, targetRow);
            if (occupied == null || !occupied.Contains(PackCellKey(clampedCol, clampedRow)))
            {
                freeCol = clampedCol;
                freeRow = clampedRow;
                return;
            }

            int bestCol = clampedCol;
            int bestRow = clampedRow + 1;
            int bestDistSq = int.MaxValue;
            int maxRadius = Math.Max(cols, occupied.Count + 4);

            for (int r = 1; r <= maxRadius; r++)
            {
                int minR = Math.Max(0, clampedRow - r);
                int maxR = clampedRow + r;
                int minC = Math.Max(0, clampedCol - r);
                int maxC = Math.Min(cols - 1, clampedCol + r);

                for (int row = minR; row <= maxR; row++)
                {
                    for (int col = minC; col <= maxC; col++)
                    {
                        if (Math.Max(Math.Abs(col - clampedCol), Math.Abs(row - clampedRow)) != r)
                        {
                            continue;
                        }

                        if (occupied.Contains(PackCellKey(col, row)))
                        {
                            continue;
                        }

                        int dc = col - clampedCol;
                        int dr = row - clampedRow;
                        int distSq = dc * dc + dr * dr;
                        if (distSq < bestDistSq ||
                            (distSq == bestDistSq && (row < bestRow || (row == bestRow && col < bestCol))))
                        {
                            bestDistSq = distSq;
                            bestCol = col;
                            bestRow = row;
                        }
                    }
                }

                if (bestDistSq < int.MaxValue)
                {
                    freeCol = bestCol;
                    freeRow = bestRow;
                    return;
                }
            }

            freeCol = clampedCol;
            freeRow = clampedRow + occupied.Count + 1;
        }

        internal static int GetColumnCount(double availableWidth)
        {
            double usableWidth = double.IsNaN(availableWidth) ||
                double.IsInfinity(availableWidth) ||
                availableWidth < CellWidth
                ? CellWidth
                : availableWidth;
            return Math.Max(1, (int)Math.Floor(usableWidth / CellWidth));
        }

        internal static int GetCellRank(Rect rect, int columns)
        {
            if (rect.IsEmpty)
            {
                return int.MaxValue;
            }

            int cols = Math.Max(1, columns);
            int col = Math.Max(0, Math.Min(cols - 1, (int)Math.Round(rect.X / CellWidth)));
            int row = Math.Max(0, (int)Math.Round(rect.Y / CellHeight));
            return row * cols + col;
        }

        internal static Point ComputeCustomPinPosition(Point visualTopLeftInHost, double availableWidth)
        {
            return ComputeCustomPinPosition(visualTopLeftInHost, availableWidth, null, null);
        }

        internal static Point ComputeCustomPinPosition(
            Point visualTopLeftInHost,
            double availableWidth,
            IList<DesktopItem> allItems,
            DesktopItem draggedItem)
        {
            int columns = GetColumnCount(availableWidth);

            double centerX = visualTopLeftInHost.X + 41.0;
            double centerY = visualTopLeftInHost.Y + 47.0;
            int targetCol = Math.Max(0, Math.Min(columns - 1, (int)Math.Floor(centerX / CellWidth)));
            int targetRow = Math.Max(0, (int)Math.Floor(centerY / CellHeight));

            HashSet<long> occupied = new HashSet<long>();
            if (allItems != null && allItems.Count > 0)
            {
                List<Rect> layoutRects = ComputeLayoutRects(allItems, availableWidth);
                for (int i = 0; i < allItems.Count && i < layoutRects.Count; i++)
                {
                    DesktopItem item = allItems[i];
                    if (item == null || ReferenceEquals(item, draggedItem))
                    {
                        continue;
                    }

                    Rect rect = layoutRects[i];
                    int col = Math.Max(0, Math.Min(columns - 1, (int)Math.Round(rect.X / CellWidth)));
                    int row = Math.Max(0, (int)Math.Round(rect.Y / CellHeight));
                    occupied.Add(PackCellKey(col, row));
                }
            }

            int chosenCol;
            int chosenRow;
            FindNearestFreeGridCell(targetCol, targetRow, columns, occupied, out chosenCol, out chosenRow);
            return new Point(chosenCol * CellWidth, chosenRow * CellHeight);
        }

        internal static List<Rect> ComputeLayoutRects(IList<DesktopItem> items, double availableWidth)
        {
            int count = items == null ? 0 : items.Count;
            List<Rect> result = new List<Rect>(count);
            if (count == 0)
            {
                return result;
            }

            for (int i = 0; i < count; i++)
            {
                result.Add(Rect.Empty);
            }

            int columns = GetColumnCount(availableWidth);
            HashSet<long> occupiedCells = new HashSet<long>();

            for (int i = 0; i < count; i++)
            {
                DesktopItem item = items[i];
                if (item == null || !item.HasCustomPosition)
                {
                    continue;
                }

                int col = Math.Max(0, Math.Min(columns - 1, (int)Math.Round(item.CustomX.Value / CellWidth)));
                int row = Math.Max(0, (int)Math.Round(item.CustomY.Value / CellHeight));
                int freeCol;
                int freeRow;
                FindNearestFreeGridCell(col, row, columns, occupiedCells, out freeCol, out freeRow);
                occupiedCells.Add(PackCellKey(freeCol, freeRow));
                result[i] = new Rect(freeCol * CellWidth, freeRow * CellHeight, CellWidth, CellHeight);
            }

            int slot = 0;
            for (int i = 0; i < count; i++)
            {
                DesktopItem item = items[i];
                if (item != null && item.HasCustomPosition)
                {
                    continue;
                }

                while (occupiedCells.Contains(PackCellKey(slot % columns, slot / columns)))
                {
                    slot++;
                }

                int col = slot % columns;
                int row = slot / columns;
                slot++;
                occupiedCells.Add(PackCellKey(col, row));
                result[i] = new Rect(col * CellWidth, row * CellHeight, CellWidth, CellHeight);
            }

            return result;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            Size childConstraint = new Size(CellWidth, CellHeight);
            foreach (UIElement child in InternalChildren)
            {
                if (child != null)
                {
                    child.Measure(childConstraint);
                }
            }

            List<DesktopItem> items = _region != null ? _region.Items : null;
            double width = double.IsInfinity(availableSize.Width) || availableSize.Width <= 0
                ? CellWidth * 4.0
                : availableSize.Width;
            List<Rect> rects = ComputeLayoutRects(items, width);

            double maxRight = 0.0;
            double maxBottom = 0.0;
            for (int i = 0; i < rects.Count; i++)
            {
                if (rects[i].Right > maxRight)
                {
                    maxRight = rects[i].Right;
                }
                if (rects[i].Bottom > maxBottom)
                {
                    maxBottom = rects[i].Bottom;
                }
            }

            double desiredW = double.IsInfinity(availableSize.Width) ? maxRight : availableSize.Width;
            return new Size(Math.Max(CellWidth, desiredW), Math.Max(CellHeight, maxBottom));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            List<DesktopItem> items = _region != null ? _region.Items : null;
            List<Rect> rects = ComputeLayoutRects(items, finalSize.Width);

            double maxBottom = 0.0;
            int childCount = InternalChildren.Count;
            int columns = GetColumnCount(finalSize.Width);
            for (int i = 0; i < childCount; i++)
            {
                UIElement child = InternalChildren[i];
                if (child == null)
                {
                    continue;
                }

                Rect target = i < rects.Count
                    ? rects[i]
                    : new Rect((i % columns) * CellWidth, (i / columns) * CellHeight, CellWidth, CellHeight);
                child.Arrange(target);
                if (target.Bottom > maxBottom)
                {
                    maxBottom = target.Bottom;
                }
            }

            return new Size(finalSize.Width, Math.Max(finalSize.Height, maxBottom));
        }
    }
}
