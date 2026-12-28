using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Shapes;

namespace GhostDesk
{
    internal class DesktopWindow : Window
    {
        private readonly AppConfig _config;
        private readonly StorageManifest _manifest;
        private readonly List<RegionControl> _regions = new List<RegionControl>();
        private Canvas _root;
        private Canvas _dragLayer;
        private Canvas _guideLayer;
        private readonly List<Line> _guideLines = new List<Line>();
        private Border _sizeBubble;
        private TextBlock _sizeBubbleText;        private DispatcherTimer _timer;
        private HwndSource _source;
        private IntPtr _hwnd = IntPtr.Zero;
        private readonly HashSet<RegionControl> _interactionRegions =
            new HashSet<RegionControl>();
        private bool _leftButtonWasDown;
        private bool _keyboardEditing;
        private DispatcherTimer _layerRestoreTimer;
        private DateTime _raiseHoldUntilUtc = DateTime.MinValue;
        private DateTime _raiseSinceUtc = DateTime.MinValue;
        private int _openContextMenuCount;
        private bool _paused;
        private bool _hoverEnabled = true;
        private uint _activateMsgId;
        private readonly Dictionary<RegionControl, DateTime> _pendingHideAtUtc =
            new Dictionary<RegionControl, DateTime>();
        private const double SnapThreshold = 20.0;
        private const double DockThreshold = 2.0;
        private const double ConnectedTolerance = 10.0;
        private const double ConnectedGap = 4.0;

        /// <summary>同一侧分区之间的统一间距（成组吸附与贴边排布都用它）。</summary>
        private const double RegionGap = 8.0;
        private const double FastTimerMilliseconds = 50.0;
        private const double IdleTimerMilliseconds = 150.0;
        private const double DeepIdleTimerMilliseconds = 400.0;
        private const double ProcessNameCacheTtlSeconds = 10.0;
        private static readonly uint CurrentProcessId = (uint)Process.GetCurrentProcess().Id;
        private readonly List<RegionControl> _movingGroup = new List<RegionControl>();
        private RegionControl _primaryMovingRegion;
        private Point _lastGroupPrimaryPosition;
        private Point _groupMoveOriginPrimaryPosition;
        private bool _hasActiveRegionMoveOrigin;
        private DateTime _lastDebugLogUtc = DateTime.MinValue;
        private readonly Dictionary<uint, ProcessNameCacheEntry> _processNameCache =
            new Dictionary<uint, ProcessNameCacheEntry>();
        private readonly StringBuilder _classNameBuilder = new StringBuilder(256);
        private readonly StringBuilder _titleBuilder = new StringBuilder(256);
        private readonly StringBuilder _processPathBuilder = new StringBuilder(512);
        private NativeMethods.WinEventDelegate _winEventDelegate;
        private IntPtr _foregroundHook = IntPtr.Zero;
        private IntPtr _minimizeHook = IntPtr.Zero;
        private IntPtr _cachedForegroundHwnd = IntPtr.Zero;
        private bool _cachedForegroundFullscreen;
        private bool _cachedForegroundIgnored;
        private bool _fullscreenDirty = true;
        private DateTime _lastFullscreenRectCheckUtc = DateTime.MinValue;
        private IntPtr _cachedDesktopHostHwnd = IntPtr.Zero;
        private DispatcherTimer _desktopZOrderTimer;
        private int _desktopZOrderRecheckRemaining;
        private DateTime _lastZOrderRecoverUtc = DateTime.MinValue;
        private bool _overlayRaised;
        private Rect _lastWorkArea = Rect.Empty;
        private bool _layoutRefreshPending;
        private int _lastCursorX = int.MinValue;
        private int _lastCursorY = int.MinValue;
        private bool _lastCursorOverDesktop;
        private RegionControl _lastHoverRegion;
        private DateTime _lastDesktopProbeUtc = DateTime.MinValue;
        public event Action ConfigChanged;
        public event Action<string> LaunchRequested;
        public event Action<bool> PausedChanged;

        private sealed class ProcessNameCacheEntry
        {
            public string Name;
            public DateTime CheckedAtUtc;
        }

        public bool HoverEnabled
        {
            get { return _hoverEnabled; }
            set { _hoverEnabled = value; }
        }

        public bool Paused
        {
            get { return _paused; }
            set
            {
                _paused = value;
                _pendingHideAtUtc.Clear();
                if (_paused)
                {
                    EnsureDesktopZOrder(true);
                }
                SetAllRegionsHidden(_paused ? false : true, _config.FadeSeconds);
                NotifyPausedChanged();
            }
        }

        private void NotifyPausedChanged()
        {
            Action<bool> handler = PausedChanged;
            if (handler != null)
            {
                handler(_paused);
            }
        }

        public DesktopWindow(AppConfig config)
            : this(config, null)
        {
        }

        public DesktopWindow(
            AppConfig config,
            StorageManifest manifest)
        {
            _config = config;
            _manifest = manifest;
            InitializeWindow();
            BuildRegions();

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(FastTimerMilliseconds);
            _timer.Tick += Timer_Tick;
            _timer.Start();

            SetAllRegionsHidden(true, 0.0);

            // 只有在分区上按下左键时才把覆盖层抬到其它窗口之上
            PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.ChangedButton != MouseButton.Left && e.ChangedButton != MouseButton.Right)
                {
                    return;
                }

                RaiseOverlayAboveWindows();
                _raiseHoldUntilUtc = DateTime.UtcNow.AddSeconds(e.ChangedButton == MouseButton.Right ? 3.5 : 1.2);
                ScheduleOverlayBottom();
            };

            GlassTheme.ContextMenuVisibilityChanged = HandleContextMenuVisibility;
        }

        public void AddRegion(RegionConfig model)
        {
            NormalizeRegionDock(model);
            if (!IsDocked(model))
            {
                ClampModel(model);
            }
            RegionControl control = new RegionControl(
                model,
                RemoveRegion,
                PersistRegionConfigChange,
                OpenItem,
                _dragLayer,
                _config.CollapseHoverTrigger,
                delegate { return _config.Regions; },
                AddItemToLaunchRegion,
                SynchronizeItemVisibility,
                _manifest);
            control.SetMoveCallbacks(BeginRegionMove, UpdateRegionMove, EndRegionMove);
            control.SetLayoutChangedCallback(RegionLayoutChanged);
            control.SetDockAnchorChangedCallback(DockAnchorChanged);
            control.SetWorkspaceProvider(delegate { return GetUsableRect(); });
            control.SetResizeSnapping(ApplyResizeGuides, delegate { ClearGuides(); });
            control.SetMaterialEditor(OpenMaterialEditor);
            control.SetItemRenamedCallback(HandleItemPathRenamed);
            control.SetGroupHoverOpenDelayMs(_config.GroupHoverOpenDelayMs ?? AppConfig.DefaultGroupHoverOpenDelayMs);
            control.SetCustomPinHoldDelayMs(_config.CustomPinHoldDelayMs ?? AppConfig.DefaultCustomPinHoldDelayMs);
            control.ApplyMaterial(_config);
            control.InteractionChanged += RegionInteractionChanged;
            _regions.Add(control);
            _root.Children.Add(control);
        }

        private bool SynchronizeItemVisibility(DesktopItem item)
        {
            return ItemStorage.SynchronizeItemVisibility(
                _config,
                item,
                _config.ShowHiddenFiles);
        }

        public void AddItemToLaunchRegion(DesktopItem item, string regionId)
        {
            if (item == null || string.IsNullOrEmpty(regionId))
            {
                return;
            }

            foreach (RegionControl region in _regions)
            {
                if (region != null &&
                    string.Equals(region.Model.Id, regionId, StringComparison.Ordinal))
                {
                    region.AddItemToLaunch(item);
                    return;
                }
            }
        }

        public void RefreshRegionItems()
        {
            foreach (RegionControl region in _regions)
            {
                region.RefreshItems();
            }
        }

        public void RefreshRegionLaunchButtons()
        {
            foreach (RegionControl region in _regions)
            {
                region.RefreshLaunchButton();
            }
        }

        private void HandleItemPathRenamed(string oldPath, string newPath, string newName)
        {
            if (_config == null || _config.Regions == null ||
                string.IsNullOrWhiteSpace(oldPath) || string.IsNullOrWhiteSpace(newPath))
            {
                return;
            }

            string normalizedOld = ItemStorage.NormalizePath(oldPath);
            if (string.IsNullOrEmpty(normalizedOld))
            {
                return;
            }

            bool changed = false;
            foreach (RegionConfig region in _config.Regions)
            {
                if (region == null || region.LaunchItems == null)
                {
                    continue;
                }

                foreach (DesktopItem launchItem in region.LaunchItems)
                {
                    if (launchItem == null || string.IsNullOrWhiteSpace(launchItem.Path))
                    {
                        continue;
                    }

                    if (string.Equals(
                            ItemStorage.NormalizePath(launchItem.Path),
                            normalizedOld,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        launchItem.Path = newPath;
                        if (!string.IsNullOrWhiteSpace(newName))
                        {
                            launchItem.Name = newName;
                        }
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                RefreshRegionLaunchButtons();
            }
        }

        public void RequestLaunch(string regionId)
        {
            Action<string> handler = LaunchRequested;
            if (handler != null)
            {
                handler(regionId);
            }
        }

        public void ApplyCollapseHoverTrigger()
        {
            foreach (RegionControl region in _regions)
            {
                region.SetCollapseHoverTrigger(_config.CollapseHoverTrigger);
            }
        }

        public void ApplyGroupHoverOpenDelay()
        {
            int delayMs = _config.GroupHoverOpenDelayMs ?? AppConfig.DefaultGroupHoverOpenDelayMs;
            foreach (RegionControl region in _regions)
            {
                region.SetGroupHoverOpenDelayMs(delayMs);
            }
        }

        public void ApplyCustomPinHoldDelay()
        {
            int delayMs = _config.CustomPinHoldDelayMs ?? AppConfig.DefaultCustomPinHoldDelayMs;
            foreach (RegionControl region in _regions)
            {
                region.SetCustomPinHoldDelayMs(delayMs);
            }
        }

        /// <summary>贴边灵敏度或安全边距变化后，按新设置重新摆放所有分区。</summary>
        public void ApplyDockSettings()
        {
            ApplyDockLayout(RegionConfig.DockTop);
            ApplyDockLayout(RegionConfig.DockBottom);
            ApplyDockLayout(RegionConfig.DockLeft);
            ApplyDockLayout(RegionConfig.DockRight);

            foreach (RegionControl region in _regions)
            {
                if (region != null && !IsDocked(region))
                {
                    ClampRegionIntoWorkspace(region);
                }
            }
        }

        private void BeginRegionMove(RegionControl region)
        {
            _movingGroup.Clear();
            _primaryMovingRegion = region;
            _hasActiveRegionMoveOrigin = true;
            if (IsSnapEnabled() && IsCtrlPressed())
            {
                BuildConnectedMoveGroup(region, _movingGroup);
            }
            else
            {
                _movingGroup.Add(region);
            }

            _lastGroupPrimaryPosition = GetRegionPosition(region);
            _groupMoveOriginPrimaryPosition = _lastGroupPrimaryPosition;
        }

        private void UpdateRegionMove(RegionControl region, double desiredX, double desiredY)
        {
            if (region == null || !ReferenceEquals(region, _primaryMovingRegion))
            {
                return;
            }

            if (!IsSnapEnabled())
            {
                double guidedX = desiredX;
                double guidedY = desiredY;
                ApplyMoveGuides(region, ref guidedX, ref guidedY, true, true);
                region.ApplyPosition(guidedX, guidedY);
                ClampMovingGroupToWorkArea();
                return;
            }

            if (_movingGroup.Count == 0 || !_movingGroup.Contains(region))
            {
                _movingGroup.Clear();
                _movingGroup.Add(region);
            }

            Point desired = new Point(desiredX, desiredY);
            Point snapped;
            bool snappedX;
            bool snappedY;
            SnapPrimaryToGroup(region, desired, out snapped, out snappedX, out snappedY);

            double snapGuideX = snapped.X;
            double snapGuideY = snapped.Y;
            ApplyMoveGuides(region, ref snapGuideX, ref snapGuideY, !snappedX, !snappedY);
            snapped = new Point(snapGuideX, snapGuideY);

            double deltaX = snapped.X - _lastGroupPrimaryPosition.X;
            double deltaY = snapped.Y - _lastGroupPrimaryPosition.Y;
            MoveGroupBy(deltaX, deltaY);

            _lastGroupPrimaryPosition = GetRegionPosition(region);
        }

        private void EndRegionMove(RegionControl region)
        {
            if (_primaryMovingRegion != null && ReferenceEquals(_primaryMovingRegion, region))
            {
                ApplyMovingGroupPlacement(region);
                _primaryMovingRegion = null;
                _hasActiveRegionMoveOrigin = false;
                _movingGroup.Clear();
                PersistConfigChange();
                ClearGuides();
                ScheduleOverlayBottom();
            }
        }

        private void ApplyMovingGroupPlacement(RegionControl region)
        {
            if (region == null || _movingGroup.Count <= 1)
            {
                ApplyDockPlacement(region, true);
                return;
            }

            // 按住 Ctrl 主动成组平移：两阶段批处理，先统一更新全部成员的模型状态再刷新布局，
            // 避免第 1 个成员脱离旧边时触发 ApplyDockLayout(previousEdge) 把同组尚未处理的成员弹回原边。
            ClampMovingGroupToWorkArea();

            HashSet<string> affectedEdges = new HashSet<string>(StringComparer.Ordinal);
            List<RegionControl> members = new List<RegionControl>(_movingGroup.Count);
            List<RegionControl> undockedMembers = new List<RegionControl>();
            HashSet<string> targetEdges = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < _movingGroup.Count; i++)
            {
                RegionControl movingRegion = _movingGroup[i];
                if (movingRegion == null)
                {
                    continue;
                }

                members.Add(movingRegion);
                NormalizeRegionDock(movingRegion.Model);
                string previousEdge = movingRegion.Model.DockEdge;
                string anchor = ConfigStore.NormalizeDockAnchor(movingRegion.Model.DockAnchor);
                string targetEdge = ResolvePlacementEdge(movingRegion, true);

                if (!string.IsNullOrEmpty(previousEdge))
                {
                    affectedEdges.Add(previousEdge);
                }

                if (!string.IsNullOrEmpty(targetEdge))
                {
                    movingRegion.Model.DockEdge = targetEdge;
                    if (string.Equals(anchor, RegionConfig.DockAnchorAuto, StringComparison.Ordinal))
                    {
                        movingRegion.Model.TitleSide = "";
                    }
                    affectedEdges.Add(targetEdge);
                    targetEdges.Add(targetEdge);
                }
                else
                {
                    movingRegion.Model.DockEdge = RegionConfig.DockNone;
                    movingRegion.Model.DockOrder = 0;
                    undockedMembers.Add(movingRegion);
                }
            }

            foreach (RegionControl movingRegion in members)
            {
                movingRegion.RefreshDockLayout();
            }

            foreach (string edge in targetEdges)
            {
                AssignDockOrdersByCurrentPosition(edge);
            }

            foreach (string edge in affectedEdges)
            {
                ApplyDockLayout(edge);
            }

            foreach (RegionControl movingRegion in undockedMembers)
            {
                ClampRegionIntoWorkspace(movingRegion);
            }
        }

        private bool TryPrepareMovingGroupForDock(
            string edge,
            out bool keepRowAtSide)
        {
            keepRowAtSide = false;
            if (_movingGroup.Count <= 1)
            {
                return true;
            }

            bool horizontalEdge =
                string.Equals(edge, RegionConfig.DockTop, StringComparison.Ordinal) ||
                string.Equals(edge, RegionConfig.DockBottom, StringComparison.Ordinal);
            bool verticalEdge =
                string.Equals(edge, RegionConfig.DockLeft, StringComparison.Ordinal) ||
                string.Equals(edge, RegionConfig.DockRight, StringComparison.Ordinal);
            if (!horizontalEdge && !verticalEdge)
            {
                return false;
            }

            bool row = IsMovingGroupAligned(true);
            bool column = IsMovingGroupAligned(false);
            if (horizontalEdge)
            {
                if (row)
                {
                    return true;
                }

                if (!column)
                {
                    return false;
                }

                ConvertMovingGroupColumnToRow();
                return true;
            }

            if (column)
            {
                return true;
            }

            if (!row)
            {
                return false;
            }

            List<RegionControl> ordered = GetOrderedMovingGroup(false);
            double gap = GetMovingGroupGap(ordered, false);
            double totalHeight = 0.0;
            foreach (RegionControl region in ordered)
            {
                double width;
                double height;
                GetRegionSize(region, out width, out height);
                totalHeight += height;
            }
            totalHeight += gap * Math.Max(0, ordered.Count - 1);
            if (totalHeight > GetWorkspaceHeight())
            {
                keepRowAtSide = true;
                return true;
            }

            ConvertMovingGroupRowToColumn();
            return true;
        }

        private void AlignMovingGroupRowToDockEdge(string edge)
        {
            Rect bounds = GetMovingGroupBounds();
            double deltaX = 0.0;
            if (string.Equals(edge, RegionConfig.DockLeft, StringComparison.Ordinal))
            {
                deltaX = -bounds.Left;
            }
            else if (string.Equals(edge, RegionConfig.DockRight, StringComparison.Ordinal))
            {
                deltaX = GetWorkspaceWidth() - bounds.Right;
            }

            MoveGroupBy(deltaX, 0.0);
        }

        private bool IsMovingGroupAligned(bool horizontal)
        {
            bool hasReference = false;
            double reference = 0.0;
            foreach (RegionControl region in _movingGroup)
            {
                Rect rect = GetRegionRect(region);
                double value = horizontal ? rect.Top : rect.Left;
                if (!hasReference)
                {
                    reference = value;
                    hasReference = true;
                    continue;
                }

                if (Math.Abs(value - reference) > ConnectedTolerance)
                {
                    return false;
                }
            }

            return true;
        }

        private void ConvertMovingGroupColumnToRow()
        {
            List<RegionControl> ordered = GetOrderedMovingGroup(true);
            double gap = GetMovingGroupGap(ordered, true);
            Rect bounds = GetMovingGroupBounds();
            double totalWidth = 0.0;
            for (int index = 0; index < ordered.Count; index++)
            {
                double width;
                double height;
                GetRegionSize(ordered[index], out width, out height);
                totalWidth += width;
            }
            totalWidth += gap * Math.Max(0, ordered.Count - 1);

            double availableWidth = GetWorkspaceWidth();
            double startX = bounds.Left + ((bounds.Width - totalWidth) * 0.5);
            startX = Math.Max(0.0, Math.Min(
                Math.Max(0.0, availableWidth - totalWidth),
                startX));
            double startY = bounds.Top;

            double x = startX;
            foreach (RegionControl region in ordered)
            {
                double width;
                double height;
                GetRegionSize(region, out width, out height);
                region.ApplyPosition(x, startY);
                x += width + gap;
            }
        }

        private void ConvertMovingGroupRowToColumn()
        {
            List<RegionControl> ordered = GetOrderedMovingGroup(false);
            double gap = GetMovingGroupGap(ordered, false);
            Rect bounds = GetMovingGroupBounds();
            double totalHeight = 0.0;
            for (int index = 0; index < ordered.Count; index++)
            {
                double width;
                double height;
                GetRegionSize(ordered[index], out width, out height);
                totalHeight += height;
            }
            totalHeight += gap * Math.Max(0, ordered.Count - 1);

            double availableHeight = GetWorkspaceHeight();
            double startY = bounds.Top + ((bounds.Height - totalHeight) * 0.5);
            startY = Math.Max(0.0, Math.Min(
                Math.Max(0.0, availableHeight - totalHeight),
                startY));
            double startX = bounds.Left;

            double y = startY;
            foreach (RegionControl region in ordered)
            {
                double width;
                double height;
                GetRegionSize(region, out width, out height);
                region.ApplyPosition(startX, y);
                y += height + gap;
            }
        }

        private List<RegionControl> GetOrderedMovingGroup(bool byTop)
        {
            List<RegionControl> ordered = new List<RegionControl>(_movingGroup);
            ordered.Sort(delegate(RegionControl first, RegionControl second)
            {
                Rect firstRect = GetRegionRect(first);
                Rect secondRect = GetRegionRect(second);
                double firstValue = byTop ? firstRect.Top : firstRect.Left;
                double secondValue = byTop ? secondRect.Top : secondRect.Left;
                int position = firstValue.CompareTo(secondValue);
                if (position != 0)
                {
                    return position;
                }

                return _regions.IndexOf(first).CompareTo(_regions.IndexOf(second));
            });
            return ordered;
        }

        private double GetMovingGroupGap(
            List<RegionControl> ordered,
            bool vertical)
        {
            if (ordered.Count <= 1)
            {
                return ConnectedGap;
            }

            double total = 0.0;
            int count = 0;
            for (int index = 1; index < ordered.Count; index++)
            {
                Rect previous = GetRegionRect(ordered[index - 1]);
                Rect current = GetRegionRect(ordered[index]);
                double gap = vertical
                    ? current.Top - previous.Bottom
                    : current.Left - previous.Right;
                if (gap >= 0.0)
                {
                    total += gap;
                    count++;
                }
            }

            if (count == 0)
            {
                return ConnectedGap;
            }

            return Math.Max(0.0, Math.Min(ConnectedTolerance, total / count));
        }

        private Rect GetMovingGroupBounds()
        {
            if (_movingGroup.Count == 0)
            {
                return Rect.Empty;
            }

            Rect bounds = GetRegionRect(_movingGroup[0]);
            for (int index = 1; index < _movingGroup.Count; index++)
            {
                bounds.Union(GetRegionRect(_movingGroup[index]));
            }

            return bounds;
        }

        private void ClearMovingGroupDockState()
        {
            foreach (RegionControl movingRegion in _movingGroup)
            {
                movingRegion.Model.DockEdge = RegionConfig.DockNone;
                movingRegion.Model.DockOrder = 0;
            }

            foreach (RegionControl movingRegion in _movingGroup)
            {
                movingRegion.RefreshDockLayout();
            }
        }

        private void AssignDockOrdersByCurrentPosition(string edge)
        {
            List<RegionControl> ordered = GetDockedRegions(edge);
            if (ordered.Count == 0)
            {
                return;
            }

            bool horizontal =
                string.Equals(edge, RegionConfig.DockTop, StringComparison.Ordinal) ||
                string.Equals(edge, RegionConfig.DockBottom, StringComparison.Ordinal);
            ordered.Sort(delegate(RegionControl first, RegionControl second)
            {
                Rect firstRect = GetRegionRect(first);
                Rect secondRect = GetRegionRect(second);
                double firstCenter = horizontal
                    ? firstRect.Left + (firstRect.Width * 0.5)
                    : firstRect.Top + (firstRect.Height * 0.5);
                double secondCenter = horizontal
                    ? secondRect.Left + (secondRect.Width * 0.5)
                    : secondRect.Top + (secondRect.Height * 0.5);
                int position = firstCenter.CompareTo(secondCenter);
                if (position != 0)
                {
                    return position;
                }

                return _regions.IndexOf(first).CompareTo(_regions.IndexOf(second));
            });

            for (int index = 0; index < ordered.Count; index++)
            {
                ordered[index].Model.DockOrder = index + 1;
            }
        }

        private void RegionLayoutChanged(RegionControl region)
        {
            if (region == null)
            {
                return;
            }

            NormalizeRegionDock(region.Model);
            if (IsDocked(region))
            {
                ApplyDockLayout(region.Model.DockEdge);
            }
        }

        /// <summary>打开单个分区的材质微调窗口，改动实时生效。</summary>
        private void OpenMaterialEditor(RegionConfig model)
        {
            if (model == null)
            {
                return;
            }

            RegionControl target = null;
            foreach (RegionControl region in _regions)
            {
                if (region != null && ReferenceEquals(region.Model, model))
                {
                    target = region;
                    break;
                }
            }

            MaterialWindow window = new MaterialWindow(
                model,
                _config,
                delegate
                {
                    if (target != null)
                    {
                        target.ApplyMaterial(_config);
                    }

                    PersistConfigChange();
                });
            window.Topmost = true;
            window.ShowDialog();
        }

        /// <summary>全局材质设置变化后，把所有分区重新刷一遍。</summary>
        public void ApplyMaterialSettings()
        {
            foreach (RegionControl region in _regions)
            {
                if (region != null)
                {
                    region.ApplyMaterial(_config);
                }
            }
        }
        /// <summary>分区贴边朝向被手动修改后，立即按新朝向贴边并落盘。</summary>
        private void DockAnchorChanged(RegionControl region)
        {
            if (region == null)
            {
                return;
            }

            ApplyDockPlacement(region, false);
            PersistConfigChange();
        }

        private void ApplyDockPlacement(RegionControl region)
        {
            ApplyDockPlacement(region, false);
        }

        private void ApplyDockPlacement(RegionControl region, bool isFromDrag)
        {
            if (region == null)
            {
                return;
            }

            NormalizeRegionDock(region.Model);
            string previousEdge = region.Model.DockEdge;
            string anchor = ConfigStore.NormalizeDockAnchor(region.Model.DockAnchor);
            string targetEdge = ResolvePlacementEdge(region, isFromDrag);
            Point releasePosition = GetRegionPosition(region);
            Rect usable = GetUsableRect();

            if (!string.IsNullOrEmpty(targetEdge))
            {
                region.Model.DockEdge = targetEdge;
                if (string.Equals(anchor, RegionConfig.DockAnchorAuto, StringComparison.Ordinal))
                {
                    region.Model.TitleSide = "";
                }

                AssignDockOrderAtPosition(region, targetEdge);
                region.RefreshDockLayout();
                if (!string.Equals(previousEdge, targetEdge, StringComparison.Ordinal))
                {
                    ApplyDockLayout(previousEdge);
                }

                double anchorPosition =
                    string.Equals(targetEdge, RegionConfig.DockTop, StringComparison.Ordinal) ||
                    string.Equals(targetEdge, RegionConfig.DockBottom, StringComparison.Ordinal)
                        ? releasePosition.X - usable.Left
                        : releasePosition.Y - usable.Top;
                ApplyDockLayout(targetEdge, region, anchorPosition);
                return;
            }

            if (!string.IsNullOrEmpty(previousEdge))
            {
                region.Model.DockEdge = RegionConfig.DockNone;
                region.Model.DockOrder = 0;
                region.RefreshDockLayout();
                ApplyDockLayout(previousEdge);
            }

            ClampRegionIntoWorkspace(region);
        }

        private string FindDockEdge(RegionControl region, bool isFromDrag)
        {
            Rect rect = GetRegionRect(region);
            double band = GetDockBand();
            Rect usable = GetUsableRect();

            double leftDistance = Math.Max(0.0, rect.Left - usable.Left);
            double topDistance = Math.Max(0.0, rect.Top - usable.Top);
            double rightDistance = Math.Max(0.0, usable.Right - rect.Right);
            double bottomDistance = Math.Max(0.0, usable.Bottom - rect.Bottom);

            double deltaX = 0.0;
            double deltaY = 0.0;
            if (isFromDrag && _hasActiveRegionMoveOrigin)
            {
                Point current = GetRegionPosition(region);
                deltaX = current.X - _groupMoveOriginPrimaryPosition.X;
                deltaY = current.Y - _groupMoveOriginPrimaryPosition.Y;
            }

            return PickDockEdgeWithHistory(
                leftDistance,
                topDistance,
                rightDistance,
                bottomDistance,
                band,
                deltaX,
                deltaY,
                region != null ? region.Model.DockEdge : "");
        }

        /// <summary>
        /// 从四个边的距离里挑一个：「进入边缘带」才贴边；距离并列时按拖动方向裁决，
        /// 避免在左下/右下角被固定判定成竖排。
        /// </summary>
        private static string PickDockEdge(
            double leftDistance,
            double topDistance,
            double rightDistance,
            double bottomDistance,
            double band,
            double deltaX,
            double deltaY)
        {
            return PickDockEdgeWithHistory(
                leftDistance,
                topDistance,
                rightDistance,
                bottomDistance,
                band,
                deltaX,
                deltaY,
                "");
        }

        internal static string PickDockEdgeWithHistory(
            double leftDistance,
            double topDistance,
            double rightDistance,
            double bottomDistance,
            double band,
            double deltaX,
            double deltaY,
            string previousEdge)
        {
            double[] distances =
            {
                leftDistance,
                topDistance,
                rightDistance,
                bottomDistance
            };
            string[] edges =
            {
                RegionConfig.DockLeft,
                RegionConfig.DockTop,
                RegionConfig.DockRight,
                RegionConfig.DockBottom
            };

            double nearest = double.MaxValue;
            for (int i = 0; i < distances.Length; i++)
            {
                if (distances[i] <= band && distances[i] < nearest)
                {
                    nearest = distances[i];
                }
            }

            if (nearest == double.MaxValue)
            {
                return RegionConfig.DockNone;
            }

            // 角落并列时优先保持原贴边方向，避免沿顶边横向平移突然被翻成贴右竖排。
            string normalizedPrev = NormalizeDockEdge(previousEdge);
            if (!string.IsNullOrEmpty(normalizedPrev))
            {
                int prevIdx = Array.IndexOf(edges, normalizedPrev);
                if (prevIdx >= 0 && distances[prevIdx] <= nearest + 1.0)
                {
                    bool prevHorizontal = prevIdx == 1 || prevIdx == 3;
                    if ((prevHorizontal && Math.Abs(deltaY) <= 12.0) ||
                        (!prevHorizontal && Math.Abs(deltaX) <= 12.0))
                    {
                        return normalizedPrev;
                    }
                }
            }

            bool preferHorizontal =
                Math.Abs(deltaY) > Math.Abs(deltaX) + 4.0;
            bool preferVertical =
                Math.Abs(deltaX) > Math.Abs(deltaY) + 4.0;

            string fallback = RegionConfig.DockNone;
            for (int i = 0; i < distances.Length; i++)
            {
                if (distances[i] > nearest + 1.0)
                {
                    continue;
                }

                bool horizontalEdge = i == 1 || i == 3;
                if (preferHorizontal && horizontalEdge)
                {
                    return edges[i];
                }
                if (preferVertical && !horizontalEdge)
                {
                    return edges[i];
                }
                if (string.IsNullOrEmpty(fallback))
                {
                    fallback = edges[i];
                }
            }

            return fallback;
        }

        /// <summary>按分区贴边模式、Alt 修饰键和边缘距离决定本次贴边的目标边。</summary>
        private string ResolvePlacementEdge(RegionControl region, bool isFromDrag)
        {
            if (region == null)
            {
                return RegionConfig.DockNone;
            }

            if (isFromDrag && IsAltPressed())
            {
                return RegionConfig.DockNone;
            }

            string anchor = ConfigStore.NormalizeDockAnchor(region.Model.DockAnchor);
            if (string.Equals(anchor, RegionConfig.DockAnchorFree, StringComparison.Ordinal))
            {
                return RegionConfig.DockNone;
            }

            if (string.Equals(anchor, RegionConfig.DockTop, StringComparison.Ordinal) ||
                string.Equals(anchor, RegionConfig.DockBottom, StringComparison.Ordinal) ||
                string.Equals(anchor, RegionConfig.DockLeft, StringComparison.Ordinal) ||
                string.Equals(anchor, RegionConfig.DockRight, StringComparison.Ordinal))
            {
                return anchor;
            }

            return FindDockEdge(region, isFromDrag);
        }

        private string FindDockEdgeForMovingGroup(RegionControl region)
        {
            if (region == null || _movingGroup.Count <= 1)
            {
                return FindDockEdge(region, true);
            }

            Rect rect = GetMovingGroupBounds();
            Rect usable = GetUsableRect();
            double band = GetDockBand();
            double leftDistance = Math.Max(0.0, rect.Left - usable.Left);
            double topDistance = Math.Max(0.0, rect.Top - usable.Top);
            double rightDistance = Math.Max(0.0, usable.Right - rect.Right);
            double bottomDistance = Math.Max(0.0, usable.Bottom - rect.Bottom);

            Point current = GetRegionPosition(region);
            double deltaX = current.X - _groupMoveOriginPrimaryPosition.X;
            double deltaY = current.Y - _groupMoveOriginPrimaryPosition.Y;
            bool row = IsMovingGroupAligned(true);
            if (!row && Math.Abs(deltaY) > Math.Abs(deltaX) + 4.0)
            {
                if (topDistance <= band &&
                    topDistance <= bottomDistance)
                {
                    return RegionConfig.DockTop;
                }
                if (bottomDistance <= band)
                {
                    return RegionConfig.DockBottom;
                }
            }
            else if (Math.Abs(deltaX) > Math.Abs(deltaY) + 4.0)
            {
                if (leftDistance <= band &&
                    leftDistance <= rightDistance)
                {
                    return RegionConfig.DockLeft;
                }
                if (rightDistance <= band)
                {
                    return RegionConfig.DockRight;
                }
            }

            return PickDockEdge(
                leftDistance,
                topDistance,
                rightDistance,
                bottomDistance,
                band,
                deltaX,
                deltaY);
        }

        private void AssignDockOrderAtPosition(RegionControl target, string edge)
        {
            if (target == null)
            {
                return;
            }

            List<RegionControl> ordered = new List<RegionControl>();
            foreach (RegionControl region in _regions)
            {
                if (region == null ||
                    ReferenceEquals(region, target) ||
                    !string.Equals(region.Model.DockEdge, edge, StringComparison.Ordinal))
                {
                    continue;
                }

                ordered.Add(region);
            }

            Rect targetRect = GetRegionRect(target);
            bool horizontal =
                string.Equals(edge, RegionConfig.DockTop, StringComparison.Ordinal) ||
                string.Equals(edge, RegionConfig.DockBottom, StringComparison.Ordinal);
            double targetCenter = horizontal
                ? targetRect.Left + (targetRect.Width * 0.5)
                : targetRect.Top + (targetRect.Height * 0.5);

            ordered.Sort(delegate(RegionControl first, RegionControl second)
            {
                Rect firstRect = GetRegionRect(first);
                Rect secondRect = GetRegionRect(second);
                double firstCenter = horizontal
                    ? firstRect.Left + (firstRect.Width * 0.5)
                    : firstRect.Top + (firstRect.Height * 0.5);
                double secondCenter = horizontal
                    ? secondRect.Left + (secondRect.Width * 0.5)
                    : secondRect.Top + (secondRect.Height * 0.5);
                int position = firstCenter.CompareTo(secondCenter);
                if (position != 0)
                {
                    return position;
                }

                return first.Model.DockOrder.CompareTo(second.Model.DockOrder);
            });

            int insertAt = ordered.Count;
            for (int index = 0; index < ordered.Count; index++)
            {
                Rect rect = GetRegionRect(ordered[index]);
                double center = horizontal
                    ? rect.Left + (rect.Width * 0.5)
                    : rect.Top + (rect.Height * 0.5);
                if (targetCenter < center)
                {
                    insertAt = index;
                    break;
                }
            }

            ordered.Insert(insertAt, target);
            for (int index = 0; index < ordered.Count; index++)
            {
                ordered[index].Model.DockOrder = index + 1;
            }
        }

        private void ApplyAllDockLayouts()
        {
            ApplyDockLayout(RegionConfig.DockTop);
            ApplyDockLayout(RegionConfig.DockBottom);
            ApplyDockLayout(RegionConfig.DockLeft);
            ApplyDockLayout(RegionConfig.DockRight);
        }

        private void ApplyDockLayout(string edge)
        {
            ApplyDockLayout(edge, null, 0.0);
        }

        private void ApplyDockLayout(
            string edge,
            RegionControl anchor,
            double anchorPosition)
        {
            edge = NormalizeDockEdge(edge);
            if (string.IsNullOrEmpty(edge))
            {
                return;
            }

            List<RegionControl> docked = GetDockedRegions(edge);

            if (docked.Count == 0)
            {
                return;
            }

            Rect usable = GetUsableRect();
            double availableWidth = usable.Width;
            double availableHeight = usable.Height;
            bool horizontal =
                string.Equals(edge, RegionConfig.DockTop, StringComparison.Ordinal) ||
                string.Equals(edge, RegionConfig.DockBottom, StringComparison.Ordinal);

            double availableAlong = horizontal ? availableWidth : availableHeight;

            List<RegionControl> ordered = new List<RegionControl>(docked);
            Dictionary<RegionControl, double> starts =
                new Dictionary<RegionControl, double>();

            // 只做「贴边 + 夹进工作区」：同一个边上放多个分区时允许重叠，
            // 不会再自动把别的分区推开（旧实现的避让逻辑会让其它分区莫名移位）。
            foreach (RegionControl region in ordered)
            {
                double width;
                double height;
                GetRegionSize(region, out width, out height);
                double size = horizontal ? width : height;

                double along = anchor != null && ReferenceEquals(region, anchor)
                    ? anchorPosition
                    : (horizontal
                        ? GetRegionPosition(region).X - usable.Left
                        : GetRegionPosition(region).Y - usable.Top);

                starts[region] = Math.Max(
                    0.0,
                    Math.Min(Math.Max(0.0, availableAlong - size), along));
            }
            foreach (RegionControl region in ordered)
            {
                double width;
                double height;
                GetRegionSize(region, out width, out height);
                double along = starts[region];

                double x;
                double y;
                if (horizontal)
                {
                    x = usable.Left + along;
                    y = string.Equals(edge, RegionConfig.DockTop, StringComparison.Ordinal)
                        ? usable.Top
                        : usable.Top + availableHeight - height;
                }
                else
                {
                    y = usable.Top + along;
                    x = string.Equals(edge, RegionConfig.DockLeft, StringComparison.Ordinal)
                        ? usable.Left
                        : usable.Left + availableWidth - width;
                }

                region.ApplyPosition(Math.Max(0.0, x), Math.Max(0.0, y));
            }
        }

        private List<RegionControl> GetDockedRegions(string edge)
        {
            List<RegionControl> docked = new List<RegionControl>();
            foreach (RegionControl region in _regions)
            {
                if (region != null &&
                    string.Equals(region.Model.DockEdge, edge, StringComparison.Ordinal))
                {
                    docked.Add(region);
                }
            }

            return docked;
        }

        private static void GetRegionSize(
            RegionControl region,
            out double width,
            out double height)
        {
            width = region.Width;
            height = region.Height;
            if (double.IsNaN(width) || width <= 0.0)
            {
                width = region.ActualWidth;
            }
            if (double.IsNaN(height) || height <= 0.0)
            {
                height = region.ActualHeight;
            }
            if (double.IsNaN(width) || width <= 0.0)
            {
                width = region.Model.Width;
            }
            if (double.IsNaN(height) || height <= 0.0)
            {
                height = region.Model.Height;
            }
        }

        /// <summary>
        /// 只把分区夹进工作区，不做贴边对齐、也不重排。
        /// 启动时用这个，保证"上次保存的布局原样还原"，不重叠的布局一个像素都不动。
        /// </summary>
        private void ClampAllRegionsIntoWorkspace()
        {
            foreach (RegionControl region in _regions)
            {
                if (region != null)
                {
                    ClampRegionIntoWorkspace(region);
                }
            }
        }

        private void ClampRegionIntoWorkspace(RegionControl region)
        {
            if (region == null)
            {
                return;
            }

            Point position = GetRegionPosition(region);
            double width;
            double height;
            GetRegionSize(region, out width, out height);
            Rect usable = GetUsableRect();
            double maximumX = Math.Max(usable.Left, usable.Right - width);
            double maximumY = Math.Max(usable.Top, usable.Bottom - height);
            double x = Math.Min(maximumX, Math.Max(usable.Left, position.X));
            double y = Math.Min(maximumY, Math.Max(usable.Top, position.Y));
            region.ApplyPosition(x, y);
        }

        private double GetWorkspaceWidth()
        {
            if (!double.IsNaN(Width) && Width > 0.0)
            {
                return Width;
            }
            if (_root != null && _root.ActualWidth > 0.0)
            {
                return _root.ActualWidth;
            }
            return SystemParameters.WorkArea.Width;
        }

        private double GetWorkspaceHeight()
        {
            if (!double.IsNaN(Height) && Height > 0.0)
            {
                return Height;
            }
            if (_root != null && _root.ActualHeight > 0.0)
            {
                return _root.ActualHeight;
            }
            return SystemParameters.WorkArea.Height;
        }

        /// <summary>
        /// 可放置分区的区域：DesktopWindow 窗口自身已定位在 SystemParameters.WorkArea，
        /// 内部 Canvas 原点 (0, 0) 即工作区左上角（已避开上/下/左/右任务栏），
        /// 因此这里直接以工作区宽高为基准扣减用户设置的四边安全边距，避免顶部或左侧任务栏被重复扣除。
        /// </summary>
        private Rect GetUsableRect()
        {
            return CalculateUsableRect(GetWorkspaceWidth(), GetWorkspaceHeight(), _config);
        }

        internal static Rect CalculateUsableRect(
            double workspaceWidth,
            double workspaceHeight,
            AppConfig config)
        {
            double left = 0.0;
            double top = 0.0;
            double right = 0.0;
            double bottom = 0.0;

            if (config != null)
            {
                left += config.GetSafeInset(RegionConfig.DockLeft);
                top += config.GetSafeInset(RegionConfig.DockTop);
                right += config.GetSafeInset(RegionConfig.DockRight);
                bottom += config.GetSafeInset(RegionConfig.DockBottom);
            }

            double width = Math.Max(80.0, workspaceWidth - left - right);
            double height = Math.Max(80.0, workspaceHeight - top - bottom);
            return new Rect(left, top, width, height);
        }

        /// <summary>贴边判定使用的边缘带宽度（像素）。</summary>
        private double GetDockBand()
        {
            return _config != null ? _config.GetEdgeDockBand() : DockThreshold;
        }


        /// <summary>拖动时按住 Alt 临时禁用贴边，方便精确摆放。</summary>
        private static bool IsAltPressed()
        {
            return (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
        }

        private static bool IsCtrlPressed()
        {
            return (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        }


        private static void NormalizeRegionDock(RegionConfig model)
        {
            if (model == null)
            {
                return;
            }

            model.DockEdge = NormalizeDockEdge(model.DockEdge);
            if (string.IsNullOrEmpty(model.DockEdge))
            {
                model.DockOrder = 0;
            }
            else if (model.DockOrder < 1)
            {
                model.DockOrder = 1;
            }
        }

        private static string NormalizeDockEdge(string edge)
        {
            if (string.IsNullOrEmpty(edge))
            {
                return RegionConfig.DockNone;
            }

            string value = edge.Trim().ToLowerInvariant();
            if (value == RegionConfig.DockTop ||
                value == RegionConfig.DockBottom ||
                value == RegionConfig.DockLeft ||
                value == RegionConfig.DockRight)
            {
                return value;
            }

            return RegionConfig.DockNone;
        }

        private static bool IsDocked(RegionControl region)
        {
            return region != null && !string.IsNullOrEmpty(region.Model.DockEdge);
        }

        private static bool IsDocked(RegionConfig model)
        {
            return model != null && !string.IsNullOrEmpty(model.DockEdge);
        }

        private bool IsSnapEnabled()
        {
            return _config.EnableSnap == true;
        }

        private static Point GetRegionPosition(RegionControl region)
        {
            return new Point(Canvas.GetLeft(region), Canvas.GetTop(region));
        }

        private static Rect GetRegionRect(RegionControl region)
        {
            Point position = GetRegionPosition(region);
            double width;
            double height;
            GetRegionSize(region, out width, out height);
            return new Rect(
                position.X,
                position.Y,
                width,
                height);
        }

        private void BuildConnectedMoveGroup(RegionControl start, List<RegionControl> group)
        {
            group.Clear();
            if (start == null)
            {
                return;
            }

            Queue<RegionControl> queue = new Queue<RegionControl>();
            HashSet<RegionControl> visited = new HashSet<RegionControl>();
            queue.Enqueue(start);
            visited.Add(start);

            while (queue.Count > 0)
            {
                RegionControl current = queue.Dequeue();
                group.Add(current);

                foreach (RegionControl other in _regions)
                {
                    if (other == null || ReferenceEquals(other, current) || visited.Contains(other))
                    {
                        continue;
                    }

                    if (AreRegionsConnected(current, other))
                    {
                        visited.Add(other);
                        queue.Enqueue(other);
                    }
                }
            }
        }

        private static bool AreRegionsConnected(RegionControl first, RegionControl second)
        {
            Rect a = GetRegionRect(first);
            Rect b = GetRegionRect(second);

            bool horizontal = (Math.Abs(a.Right - b.Left) <= ConnectedTolerance ||
                Math.Abs(b.Right - a.Left) <= ConnectedTolerance) &&
                (Math.Abs(a.Top - b.Top) <= ConnectedTolerance ||
                 Math.Abs(a.Bottom - b.Bottom) <= ConnectedTolerance);

            bool vertical = (Math.Abs(a.Bottom - b.Top) <= ConnectedTolerance ||
                Math.Abs(b.Bottom - a.Top) <= ConnectedTolerance) &&
                (Math.Abs(a.Left - b.Left) <= ConnectedTolerance ||
                 Math.Abs(a.Right - b.Right) <= ConnectedTolerance);

            return horizontal || vertical;
        }

        private void SnapPrimaryToGroup(
            RegionControl primary,
            Point desired,
            out Point snapped,
            out bool snappedX,
            out bool snappedY)
        {
            snapped = desired;
            snappedX = false;
            snappedY = false;

            double primaryWidth;
            double primaryHeight;
            GetRegionSize(primary, out primaryWidth, out primaryHeight);

            double primaryLeft = desired.X;
            double primaryTop = desired.Y;
            double primaryRight = desired.X + primaryWidth;
            double primaryBottom = desired.Y + primaryHeight;
            double bestDistance = double.MaxValue;
            double bestX = desired.X;
            double bestY = desired.Y;
            bool bestSnappedX = false;
            bool bestSnappedY = false;

            foreach (RegionControl other in _regions)
            {
                if (other == null ||
                    ReferenceEquals(other, primary) ||
                    _movingGroup.Contains(other))
                {
                    continue;
                }

                Rect rect = GetRegionRect(other);
                bool sameRowTop = Math.Abs(primaryTop - rect.Top) <= SnapThreshold;
                bool sameRowBottom = Math.Abs(primaryBottom - rect.Bottom) <= SnapThreshold;
                bool sameColLeft = Math.Abs(primaryLeft - rect.Left) <= SnapThreshold;
                bool sameColRight = Math.Abs(primaryRight - rect.Right) <= SnapThreshold;

                bool nearLeftOfOther = Math.Abs(primaryRight + RegionGap - rect.Left) <= SnapThreshold;
                bool nearRightOfOther = Math.Abs(primaryLeft - RegionGap - rect.Right) <= SnapThreshold;
                bool nearTopOfOther = Math.Abs(primaryBottom + RegionGap - rect.Top) <= SnapThreshold;
                bool nearBottomOfOther = Math.Abs(primaryTop - RegionGap - rect.Bottom) <= SnapThreshold;

                if (nearLeftOfOther)
                {
                    double targetX = rect.Left - primaryWidth - RegionGap;
                    if (sameRowTop)
                    {
                        TrySnapCandidate(ref bestDistance, ref bestX, ref bestY, ref bestSnappedX, ref bestSnappedY, targetX, rect.Top, true, true, desired);
                    }
                    if (sameRowBottom)
                    {
                        TrySnapCandidate(ref bestDistance, ref bestX, ref bestY, ref bestSnappedX, ref bestSnappedY, targetX, rect.Bottom - primaryHeight, true, true, desired);
                    }
                }
                if (nearRightOfOther)
                {
                    double targetX = rect.Right + RegionGap;
                    if (sameRowTop)
                    {
                        TrySnapCandidate(ref bestDistance, ref bestX, ref bestY, ref bestSnappedX, ref bestSnappedY, targetX, rect.Top, true, true, desired);
                    }
                    if (sameRowBottom)
                    {
                        TrySnapCandidate(ref bestDistance, ref bestX, ref bestY, ref bestSnappedX, ref bestSnappedY, targetX, rect.Bottom - primaryHeight, true, true, desired);
                    }
                }
                if (nearTopOfOther)
                {
                    double targetY = rect.Top - primaryHeight - RegionGap;
                    if (sameColLeft)
                    {
                        TrySnapCandidate(ref bestDistance, ref bestX, ref bestY, ref bestSnappedX, ref bestSnappedY, rect.Left, targetY, true, true, desired);
                    }
                    if (sameColRight)
                    {
                        TrySnapCandidate(ref bestDistance, ref bestX, ref bestY, ref bestSnappedX, ref bestSnappedY, rect.Right - primaryWidth, targetY, true, true, desired);
                    }
                }
                if (nearBottomOfOther)
                {
                    double targetY = rect.Bottom + RegionGap;
                    if (sameColLeft)
                    {
                        TrySnapCandidate(ref bestDistance, ref bestX, ref bestY, ref bestSnappedX, ref bestSnappedY, rect.Left, targetY, true, true, desired);
                    }
                    if (sameColRight)
                    {
                        TrySnapCandidate(ref bestDistance, ref bestX, ref bestY, ref bestSnappedX, ref bestSnappedY, rect.Right - primaryWidth, targetY, true, true, desired);
                    }
                }
            }

            snapped = new Point(bestX, bestY);
            snappedX = bestSnappedX;
            snappedY = bestSnappedY;
        }

        private static void TrySnapCandidate(
            ref double bestDistance,
            ref double bestX,
            ref double bestY,
            ref bool bestSnappedX,
            ref bool bestSnappedY,
            double x,
            double y,
            bool snapX,
            bool snapY,
            Point desired)
        {
            double dx = x - desired.X;
            double dy = y - desired.Y;
            double distance = (dx * dx) + (dy * dy);
            if (distance >= bestDistance)
            {
                return;
            }

            bestDistance = distance;
            bestX = x;
            bestY = y;
            bestSnappedX = snapX;
            bestSnappedY = snapY;
        }
        private void MoveGroupBy(double deltaX, double deltaY)
        {
            foreach (RegionControl region in _movingGroup)
            {
                Point position = GetRegionPosition(region);
                region.ApplyPosition(position.X + deltaX, position.Y + deltaY);
            }

            ClampMovingGroupToWorkArea();
        }

        private void ClampMovingGroupToWorkArea()
        {
            if (_movingGroup.Count == 0)
            {
                return;
            }

            Rect usable = GetUsableRect();
            double left = usable.Left;
            double top = usable.Top;
            double right = usable.Right;
            double bottom = usable.Bottom;

            double minX = double.MaxValue;
            double minY = double.MaxValue;
            double maxX = double.MinValue;
            double maxY = double.MinValue;

            foreach (RegionControl region in _movingGroup)
            {
                Rect rect = GetRegionRect(region);
                if (rect.Left < minX)
                {
                    minX = rect.Left;
                }
                if (rect.Top < minY)
                {
                    minY = rect.Top;
                }
                if (rect.Right > maxX)
                {
                    maxX = rect.Right;
                }
                if (rect.Bottom > maxY)
                {
                    maxY = rect.Bottom;
                }
            }

            double adjustX = 0.0;
            double adjustY = 0.0;
            double groupWidth = maxX - minX;
            double groupHeight = maxY - minY;
            if (groupWidth > (right - left))
            {
                adjustX = left - minX;
            }
            else if (minX < left)
            {
                adjustX = left - minX;
            }
            else if (maxX > right)
            {
                adjustX = right - maxX;
            }

            if (groupHeight > (bottom - top))
            {
                adjustY = top - minY;
            }
            else if (minY < top)
            {
                adjustY = top - minY;
            }
            else if (maxY > bottom)
            {
                adjustY = bottom - maxY;
            }

            if (adjustX == 0.0 && adjustY == 0.0)
            {
                return;
            }

            foreach (RegionControl region in _movingGroup)
            {
                Point position = GetRegionPosition(region);
                region.ApplyPosition(position.X + adjustX, position.Y + adjustY);
            }
        }

        public void RemoveRegion(RegionControl control)
        {
            if (control != null &&
                !RestoreStorageItemsBeforeRegionRemoval(control.Model))
            {
                return;
            }

            string dockEdge = control == null
                ? RegionConfig.DockNone
                : NormalizeDockEdge(control.Model.DockEdge);

            if (_primaryMovingRegion != null && ReferenceEquals(_primaryMovingRegion, control))
            {
                _primaryMovingRegion = null;
                _movingGroup.Clear();
            }
            else
            {
                _movingGroup.Remove(control);
            }

            if (control != null)
            {
                control.ReleaseInteractionState();
                _interactionRegions.Remove(control);
            }

            if (_regions.Remove(control))
            {
                _pendingHideAtUtc.Remove(control);
                _config.Regions.Remove(control.Model);
                _root.Children.Remove(control);
                ApplyDockLayout(dockEdge);
                PersistConfigChange();
            }
        }

        public bool RemoveRegionById(string id)
        {
            foreach (RegionControl region in _regions)
            {
                if (string.Equals(region.Model.Id, id, StringComparison.Ordinal))
                {
                    RemoveRegion(region);
                    return true;
                }
            }

            return false;
        }

        public bool ResetRegionPosition(string id)
        {
            for (int index = 0; index < _regions.Count; index++)
            {
                RegionControl region = _regions[index];
                if (!string.Equals(region.Model.Id, id, StringComparison.Ordinal))
                {
                    continue;
                }

                RegionConfig model = region.Model;
                model.DockEdge = RegionConfig.DockNone;
                model.DockOrder = 0;
                region.RefreshDockLayout();
                model.X = 48 + ((index % 4) * 420);
                model.Y = 48 + ((index / 4) * 260);
                ClampModel(model);
                Canvas.SetLeft(region, model.X);
                Canvas.SetTop(region, model.Y);
                ApplyAllDockLayouts();
                PersistConfigChange();
                return true;
            }

            return false;
        }

        private bool RestoreStorageItemsBeforeRegionRemoval(RegionConfig region)
        {
            if (region == null)
            {
                return true;
            }

            HashSet<string> processed = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            bool failed = false;
            failed |= RestoreStorageItemsBeforeRegionRemoval(
                region,
                region.Items,
                processed);
            failed |= RestoreStorageItemsBeforeRegionRemoval(
                region,
                region.LaunchItems,
                processed);
            return !failed;
        }

        private bool RestoreStorageItemsBeforeRegionRemoval(
            RegionConfig region,
            List<DesktopItem> items,
            HashSet<string> processed)
        {
            if (items == null)
            {
                return false;
            }

            bool failed = false;
            foreach (DesktopItem item in DesktopItem.EnumerateLeafItems(items))
            {
                if (item == null ||
                    !ItemStorage.IsManagedPath(item.Path))
                {
                    continue;
                }

                string sourcePath = ItemStorage.NormalizePath(item.Path);
                if (string.IsNullOrEmpty(sourcePath) ||
                    !processed.Add(sourcePath) ||
                    IsStoragePathReferencedOutside(region, sourcePath))
                {
                    continue;
                }

                try
                {
                    string destination = ItemStorage.MoveToDesktop(item);
                    UpdateRestoredRegionItemPaths(region, sourcePath, destination);
                }
                catch (Exception ex)
                {
                    failed = true;
                    MessageBox.Show(
                        "无法将这个项目放回桌面，分区已保留：\n" +
                        item.Name +
                        "\n\n" +
                        ex.Message,
                        "GhostDesk",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
            }

            return failed;
        }

        private bool IsStoragePathReferencedOutside(
            RegionConfig sourceRegion,
            string path)
        {
            foreach (RegionConfig region in _config.Regions)
            {
                if (region == null || ReferenceEquals(region, sourceRegion))
                {
                    continue;
                }

                if (ContainsStoragePath(region.Items, path) ||
                    ContainsStoragePath(region.LaunchItems, path))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ContainsStoragePath(
            List<DesktopItem> items,
            string path)
        {
            if (items == null)
            {
                return false;
            }

            foreach (DesktopItem item in DesktopItem.EnumerateLeafItems(items))
            {
                if (item != null &&
                    string.Equals(
                        ItemStorage.NormalizePath(item.Path),
                        path,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static void UpdateRestoredRegionItemPaths(
            RegionConfig region,
            string sourcePath,
            string destination)
        {
            UpdateRestoredRegionItemPaths(region.Items, sourcePath, destination);
            UpdateRestoredRegionItemPaths(region.LaunchItems, sourcePath, destination);
        }

        private static void UpdateRestoredRegionItemPaths(
            List<DesktopItem> items,
            string sourcePath,
            string destination)
        {
            if (items == null)
            {
                return;
            }

            foreach (DesktopItem item in DesktopItem.EnumerateLeafItems(items))
            {
                if (item != null &&
                    string.Equals(
                        ItemStorage.NormalizePath(item.Path),
                        sourcePath,
                        StringComparison.OrdinalIgnoreCase))
                {
                    item.Path = destination;
                    item.Name = ItemStorage.GetDisplayNameForPath(destination);
                }
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_timer != null)
            {
                _timer.Stop();
                _timer = null;
            }
            if (_layerRestoreTimer != null)
            {
                _layerRestoreTimer.Stop();
                _layerRestoreTimer = null;
            }
            if (_desktopZOrderTimer != null)
            {
                _desktopZOrderTimer.Stop();
                _desktopZOrderTimer = null;
            }
            if (_foregroundHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_foregroundHook);
                _foregroundHook = IntPtr.Zero;
            }
            if (_minimizeHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_minimizeHook);
                _minimizeHook = IntPtr.Zero;
            }
            _winEventDelegate = null;
            if (_source != null)
            {
                _source.RemoveHook(WndProc);
                _source = null;
            }
            if (GlassTheme.ContextMenuVisibilityChanged == (Action<bool>)HandleContextMenuVisibility)
            {
                GlassTheme.ContextMenuVisibilityChanged = null;
            }
            base.OnClosed(e);
        }

        private void InitializeWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = false;
            ShowActivated = false;
            Focusable = true;
            ApplyDesktopAreaBounds();

            SourceInitialized += DesktopWindow_SourceInitialized;
            Loaded += DesktopWindow_Loaded;
        }

        private void ApplyDesktopAreaBounds()
        {
            Rect workArea = SystemParameters.WorkArea;
            _lastWorkArea = workArea;
            double height = workArea.Height;

            Left = workArea.Left;
            Top = workArea.Top;
            Width = workArea.Width;
            Height = height;

            if (_dragLayer != null)
            {
                _dragLayer.Width = Width;
                _dragLayer.Height = Height;
            }

            if (_guideLayer != null)
            {
                _guideLayer.Width = Width;
                _guideLayer.Height = Height;
            }

            if (_root != null)
            {
                _root.UpdateLayout();
            }
        }

        private void RefreshDesktopLayout(bool alignDockedRegions = true)
        {
            ApplyDesktopAreaBounds();

            if (!alignDockedRegions)
            {
                ClampAllRegionsIntoWorkspace();
                return;
            }

            ApplyAllDockLayouts();

            foreach (RegionControl region in _regions)
            {
                if (region != null && !IsDocked(region))
                {
                    ClampRegionIntoWorkspace(region);
                }
            }
        }

        private void BuildRegions()
        {
            _root = new Canvas();
            _root.Background = null;
            _root.HorizontalAlignment = HorizontalAlignment.Stretch;
            _root.VerticalAlignment = VerticalAlignment.Stretch;
            _root.ClipToBounds = false;
            Content = _root;

            _dragLayer = new Canvas();
            _dragLayer.HorizontalAlignment = HorizontalAlignment.Stretch;
            _dragLayer.VerticalAlignment = VerticalAlignment.Stretch;
            _dragLayer.Width = Width;
            _dragLayer.Height = Height;
            _dragLayer.IsHitTestVisible = false;
            _dragLayer.Background = null;
            _dragLayer.ClipToBounds = false;
            Panel.SetZIndex(_dragLayer, 1000000);

            _guideLayer = new Canvas();
            _guideLayer.HorizontalAlignment = HorizontalAlignment.Stretch;
            _guideLayer.VerticalAlignment = VerticalAlignment.Stretch;
            _guideLayer.Width = Width;
            _guideLayer.Height = Height;
            _guideLayer.IsHitTestVisible = false;
            _guideLayer.Background = null;
            _guideLayer.ClipToBounds = false;
            Panel.SetZIndex(_guideLayer, 1000001);

            foreach (RegionConfig model in _config.Regions)
            {
                AddRegion(model);
            }

            _root.Children.Add(_dragLayer);
            _root.Children.Add(_guideLayer);

            // 启动还原：收起状态的分区尺寸是 44，位置却还是上次保存的，
            // 贴右的窄条会因此离屏幕右边差一大截，这里统一按真实尺寸重新贴边。
            foreach (RegionControl region in _regions)
            {
                if (region != null)
                {
                    region.RealignAfterRestore();
                }
            }

            ApplyDockSettings();
            ClampAllRegionsIntoWorkspace();
        }

        private void DesktopWindow_SourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            _source = PresentationSource.FromVisual(this) as HwndSource;
            if (_source != null)
            {
                _source.AddHook(WndProc);
            }

            long exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            exStyle |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));
            UpdateInputTransparency();

            _activateMsgId = NativeMethods.RegisterWindowMessage(
                "GhostDesk_Activate_20261016");

            InstallWinEventHooks();
        }

        private void InstallWinEventHooks()
        {
            if (_winEventDelegate != null)
            {
                return;
            }

            _winEventDelegate = OnWinEvent;
            uint flags = NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS;
            _foregroundHook = NativeMethods.SetWinEventHook(
                NativeMethods.EVENT_SYSTEM_FOREGROUND,
                NativeMethods.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero,
                _winEventDelegate,
                0,
                0,
                flags);
            _minimizeHook = NativeMethods.SetWinEventHook(
                NativeMethods.EVENT_SYSTEM_MINIMIZESTART,
                NativeMethods.EVENT_SYSTEM_MINIMIZEEND,
                IntPtr.Zero,
                _winEventDelegate,
                0,
                0,
                flags);
        }

        private void OnWinEvent(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            _fullscreenDirty = true;
            _cachedForegroundHwnd = IntPtr.Zero;
            ScheduleDesktopZOrderCheck(3);
        }

        private void UpdateInputTransparency()
        {
            if (_hwnd == IntPtr.Zero)
            {
                return;
            }

            long exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            long layeredStyle = (exStyle | NativeMethods.WS_EX_LAYERED) & ~NativeMethods.WS_EX_TRANSPARENT;

            if (layeredStyle != exStyle)
            {
                NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(layeredStyle));
            }
        }

        public void SetKeyboardEditing(bool editing)
        {
            if (_hwnd == IntPtr.Zero || _keyboardEditing == editing)
            {
                return;
            }

            _keyboardEditing = editing;
            long exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
            if (editing)
            {
                exStyle &= ~NativeMethods.WS_EX_NOACTIVATE;
            }
            else
            {
                exStyle |= NativeMethods.WS_EX_NOACTIVATE;
            }

            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));

            if (editing)
            {
                NativeMethods.SetWindowPos(
                    _hwnd,
                    NativeMethods.HWND_TOP,
                    0,
                    0,
                    0,
                    0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE |
                    NativeMethods.SWP_SHOWWINDOW | NativeMethods.SWP_NOOWNERZORDER);
                NativeMethods.SetActiveWindow(_hwnd);
                NativeMethods.SetForegroundWindow(_hwnd);
                NativeMethods.SetFocus(_hwnd);
            }
            else
            {
                PositionBottom();
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_activateMsgId != 0 &&
                msg == unchecked((int)_activateMsgId))
            {
                HandleActivateFromSecondInstance();
                handled = true;
                return IntPtr.Zero;
            }

            if (msg == NativeMethods.WM_DISPLAYCHANGE ||
                (msg == NativeMethods.WM_SETTINGCHANGE &&
                 (wParam == new IntPtr(NativeMethods.SPI_SETWORKAREA) ||
                  SystemParameters.WorkArea != _lastWorkArea)))
            {
                if (!_layoutRefreshPending)
                {
                    _layoutRefreshPending = true;
                    Dispatcher.BeginInvoke(
                        DispatcherPriority.Background,
                        new Action(delegate
                        {
                            _layoutRefreshPending = false;
                            RefreshDesktopLayout();
                            EnsureDesktopZOrder(true);
                        }));
                }
            }

            if (msg != NativeMethods.WM_NCHITTEST)
            {
                return IntPtr.Zero;
            }

            handled = true;

            int screenX = unchecked((short)((long)lParam & 0xFFFF));
            int screenY = unchecked((short)(((long)lParam >> 16) & 0xFFFF));
            Point point = PointFromScreen(new Point(screenX, screenY));
            DependencyObject hit = InputHitTest(point) as DependencyObject;

            return IsInsideRegion(hit)
                ? new IntPtr(NativeMethods.HTCLIENT)
                : new IntPtr(NativeMethods.HTTRANSPARENT);
        }

        private static bool IsInsideRegion(DependencyObject target)
        {
            while (target != null)
            {
                if (target is RegionControl)
                {
                    return true;
                }

                target = VisualTreeHelper.GetParent(target);
            }

            return false;
        }

        private void ShowRegionsForHotkey()
        {
            if (!IsVisible)
            {
                Show();
            }

            _paused = false;
            NotifyPausedChanged();
            _pendingHideAtUtc.Clear();
            EnsureDesktopZOrder(true);
            foreach (RegionControl region in _regions)
            {
                region.SetHidden(false, _config.FadeSeconds);
            }
        }

        private string GetCachedProcessName(uint processId)
        {
            if (processId == 0)
            {
                return "";
            }

            DateTime nowUtc = DateTime.UtcNow;
            ProcessNameCacheEntry cached;
            if (_processNameCache.TryGetValue(processId, out cached) &&
                cached != null &&
                (nowUtc - cached.CheckedAtUtc).TotalSeconds < ProcessNameCacheTtlSeconds)
            {
                return cached.Name;
            }

            if (_processNameCache.Count > 64)
            {
                List<uint> expired = new List<uint>();
                foreach (KeyValuePair<uint, ProcessNameCacheEntry> pair in _processNameCache)
                {
                    if (pair.Value == null || (nowUtc - pair.Value.CheckedAtUtc).TotalSeconds >= 30.0)
                    {
                        expired.Add(pair.Key);
                    }
                }
                for (int i = 0; i < expired.Count; i++)
                {
                    _processNameCache.Remove(expired[i]);
                }
            }

            string processName = QueryProcessNameNative(processId);
            _processNameCache[processId] = new ProcessNameCacheEntry
            {
                Name = processName,
                CheckedAtUtc = nowUtc
            };
            return processName;
        }

        private string QueryProcessNameNative(uint processId)
        {
            IntPtr hProcess = IntPtr.Zero;
            try
            {
                hProcess = NativeMethods.OpenProcess(
                    NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION,
                    false,
                    processId);
                if (hProcess == IntPtr.Zero)
                {
                    return "";
                }

                _processPathBuilder.Length = 0;
                uint size = (uint)_processPathBuilder.Capacity;
                if (!NativeMethods.QueryFullProcessImageName(hProcess, 0, _processPathBuilder, ref size) ||
                    size == 0)
                {
                    return "";
                }

                string fullPath = _processPathBuilder.ToString(0, (int)size);
                return System.IO.Path.GetFileNameWithoutExtension(fullPath) ?? "";
            }
            catch
            {
                return "";
            }
            finally
            {
                if (hProcess != IntPtr.Zero)
                {
                    NativeMethods.CloseHandle(hProcess);
                }
            }
        }

        private bool IsScreenshotCaptureWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }

            _classNameBuilder.Length = 0;
            NativeMethods.GetClassName(hwnd, _classNameBuilder, _classNameBuilder.Capacity);
            string windowClass = _classNameBuilder.ToString();
            if (!string.IsNullOrWhiteSpace(windowClass))
            {
                string normalizedClass = windowClass.ToLowerInvariant();
                if (normalizedClass.Contains("screenclip") ||
                    normalizedClass.Contains("snipping") ||
                    normalizedClass.Contains("screensketch") ||
                    normalizedClass.Contains("screen sketch") ||
                    normalizedClass.Contains("screen capture"))
                {
                    return true;
                }
            }

            uint processId;
            NativeMethods.GetWindowThreadProcessId(hwnd, out processId);
            string processName = GetCachedProcessName(processId);

            if (!string.IsNullOrWhiteSpace(processName))
            {
                string normalizedProcess = processName.ToLowerInvariant();
                if (normalizedProcess.StartsWith("snippingtool", StringComparison.Ordinal) ||
                    normalizedProcess.StartsWith("screensketch", StringComparison.Ordinal) ||
                    normalizedProcess.StartsWith("screenclip", StringComparison.Ordinal) ||
                    normalizedProcess.StartsWith("snipaste", StringComparison.Ordinal) ||
                    normalizedProcess.StartsWith("greenshot", StringComparison.Ordinal) ||
                    normalizedProcess.StartsWith("sharex", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            _titleBuilder.Length = 0;
            NativeMethods.GetWindowText(hwnd, _titleBuilder, _titleBuilder.Capacity);
            string title = _titleBuilder.ToString();
            if (!string.IsNullOrWhiteSpace(title))
            {
                string normalizedTitle = title.ToLowerInvariant();
                if (normalizedTitle.Contains("snipping tool") ||
                    normalizedTitle.Contains("screen sketch") ||
                    normalizedTitle.Contains("截图工具") ||
                    normalizedTitle.Contains("屏幕截图"))
                {
                    return true;
                }
            }

            return false;
        }

        private void HandleActivateFromSecondInstance()
        {
            Dispatcher.BeginInvoke(
                DispatcherPriority.Normal,
                new Action(delegate
                {
                    ShowRegionsForHotkey();
                }));
        }

        private void DesktopWindow_Loaded(object sender, RoutedEventArgs e)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                RefreshDesktopLayout(false);
                PositionBottom();

                UpdateInputTransparency();
            }));
        }

        /// <summary>把覆盖层抬到普通窗口之上，让正在操作的分区不被遮住。</summary>
        /// <summary>当前前台窗口是不是 GhostDesk 自己的其它窗口（设置页等）。</summary>
        private bool IsOwnDialogForeground()
        {
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            if (foreground == IntPtr.Zero || foreground == _hwnd)
            {
                return false;
            }

            uint owner;
            NativeMethods.GetWindowThreadProcessId(foreground, out owner);
            return owner == CurrentProcessId;
        }

        /// <summary>鼠标是不是停在某个分区上（决定要不要把覆盖层留在最上层）。</summary>
        private bool IsCursorOverAnyRegion()
        {
            try
            {
                System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
                Point local = PointFromScreen(new Point(cursor.X, cursor.Y));
                return FindRegionAt(local) != null;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>右键菜单打开时取消覆盖层置顶，否则菜单会被分区挡住。</summary>
        private void SuspendOverlayTopmost()
        {
            if (_hwnd == IntPtr.Zero)
            {
                return;
            }

            _overlayRaised = false;
            NativeMethods.SetWindowPos(
                _hwnd,
                NativeMethods.HWND_NOTOPMOST,
                0,
                0,
                0,
                0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE |
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
        }

        private void HandleContextMenuVisibility(bool opened)
        {
            if (opened)
            {
                _openContextMenuCount++;
                SuspendOverlayTopmost();
                return;
            }

            if (_openContextMenuCount > 0)
            {
                _openContextMenuCount--;
            }

            if (_openContextMenuCount == 0)
            {
                ScheduleOverlayBottom();
            }
        }

        private void RaiseOverlayAboveWindows()
        {
            if (_hwnd == IntPtr.Zero ||
                IsOwnDialogForeground() ||
                _openContextMenuCount > 0)
            {
                return;
            }

            if (_layerRestoreTimer != null)
            {
                _layerRestoreTimer.Stop();
            }

            _raiseSinceUtc = DateTime.UtcNow;
            _overlayRaised = true;

            // 前台窗口属于别的进程时，HWND_TOP 会被前台锁定挡住，必须临时置顶才能压上去
            NativeMethods.SetWindowPos(
                _hwnd,
                NativeMethods.HWND_TOPMOST,
                0,
                0,
                0,
                0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE |
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
        }

        /// <summary>
        /// 交互（拖动、右键菜单、重命名）结束后把覆盖层放回普通窗口之下，
        /// 避免分区长期浮在其他程序上面。
        /// </summary>
        private void ScheduleOverlayBottom()
        {
            if (_layerRestoreTimer == null)
            {
                _layerRestoreTimer = new DispatcherTimer();
                _layerRestoreTimer.Interval = TimeSpan.FromMilliseconds(400);
                _layerRestoreTimer.Tick += delegate
                {
                    _layerRestoreTimer.Stop();
                    bool busy = _interactionRegions.Count > 0 ||
                        _primaryMovingRegion != null ||
                        _keyboardEditing;
                    if (busy)
                    {
                        return;
                    }

                    bool raisedTooLong =
                        (DateTime.UtcNow - _raiseSinceUtc).TotalSeconds > 6.0;
                    if (!raisedTooLong &&
                        (DateTime.UtcNow < _raiseHoldUntilUtc || IsCursorOverAnyRegion()))
                    {
                        // 刚点过、或鼠标还停在分区上：稍后再看
                        _layerRestoreTimer.Start();
                        return;
                    }

                    PositionBottom();
                };
            }

            _layerRestoreTimer.Stop();
            _layerRestoreTimer.Start();
        }

        /// <summary>是否显示对齐参考线（默认开启）。</summary>
        private bool GuidesEnabled()
        {
            return _config == null || _config.EnableGuides != false;
        }

        private void ClearGuides()
        {
            if (_guideLayer == null)
            {
                return;
            }

            foreach (Line line in _guideLines)
            {
                _guideLayer.Children.Remove(line);
            }

            _guideLines.Clear();

            if (_sizeBubble != null)
            {
                _guideLayer.Children.Remove(_sizeBubble);
                _sizeBubble = null;
                _sizeBubbleText = null;
            }
        }

        private void DrawGuide(double? verticalX, double? horizontalY)
        {
            if (_guideLayer == null)
            {
                return;
            }

            foreach (Line line in _guideLines)
            {
                _guideLayer.Children.Remove(line);
            }

            _guideLines.Clear();

            Brush brush = GlassTheme.CreateBrush(220, 139, 226, 255);
            double width = GetWorkspaceWidth();
            double height = GetWorkspaceHeight();

            if (verticalX.HasValue)
            {
                Line v = new Line();
                v.X1 = verticalX.Value;
                v.X2 = verticalX.Value;
                v.Y1 = 0;
                v.Y2 = height;
                v.Stroke = brush;
                v.StrokeThickness = 1;
                v.SnapsToDevicePixels = true;
                _guideLayer.Children.Add(v);
                _guideLines.Add(v);
            }

            if (horizontalY.HasValue)
            {
                Line h = new Line();
                h.X1 = 0;
                h.X2 = width;
                h.Y1 = horizontalY.Value;
                h.Y2 = horizontalY.Value;
                h.Stroke = brush;
                h.StrokeThickness = 1;
                h.SnapsToDevicePixels = true;
                _guideLayer.Children.Add(h);
                _guideLines.Add(h);
            }
        }

        private List<Rect> GetGuideTargetRects(RegionControl primary)
        {
            List<Rect> targets = new List<Rect>();
            targets.Add(GetUsableRect());

            foreach (RegionControl region in _regions)
            {
                if (region == null ||
                    ReferenceEquals(region, primary) ||
                    _movingGroup.Contains(region))
                {
                    continue;
                }

                Rect rect = GetRegionRect(region);
                if (rect.Width > 1.0 && rect.Height > 1.0)
                {
                    targets.Add(rect);
                }
            }

            return targets;
        }

        /// <summary>拖动时按其它分区/工作区的边与中线吸附，并画出参考线。</summary>
        private void ApplyMoveGuides(
            RegionControl primary,
            ref double x,
            ref double y,
            bool allowSnapX = true,
            bool allowSnapY = true)
        {
            if (!GuidesEnabled() || primary == null)
            {
                ClearGuides();
                return;
            }

            double width;
            double height;
            GetRegionSize(primary, out width, out height);
            const double tolerance = 7.0;

            List<Rect> targets = GetGuideTargetRects(primary);

            double bestDx = 0.0;
            double bestDxDistance = double.MaxValue;
            double guideX = 0.0;
            bool hasGuideX = false;

            if (allowSnapX)
            {
                double[] myXs = { x, x + (width / 2.0), x + width };
                foreach (Rect target in targets)
                {
                    double[] targetXs =
                    {
                        target.Left,
                        target.Left + (target.Width / 2.0),
                        target.Right
                    };

                    foreach (double myX in myXs)
                    {
                        foreach (double targetX in targetXs)
                        {
                            double distance = Math.Abs(targetX - myX);
                            if (distance <= tolerance && distance < bestDxDistance)
                            {
                                bestDxDistance = distance;
                                bestDx = targetX - myX;
                                guideX = targetX;
                                hasGuideX = true;
                            }
                        }
                    }
                }
            }

            double bestDy = 0.0;
            double bestDyDistance = double.MaxValue;
            double guideY = 0.0;
            bool hasGuideY = false;

            if (allowSnapY)
            {
                double[] myYs = { y, y + (height / 2.0), y + height };
                foreach (Rect target in targets)
                {
                    double[] targetYs =
                    {
                        target.Top,
                        target.Top + (target.Height / 2.0),
                        target.Bottom
                    };

                    foreach (double myY in myYs)
                    {
                        foreach (double targetY in targetYs)
                        {
                            double distance = Math.Abs(targetY - myY);
                            if (distance <= tolerance && distance < bestDyDistance)
                            {
                                bestDyDistance = distance;
                                bestDy = targetY - myY;
                                guideY = targetY;
                                hasGuideY = true;
                            }
                        }
                    }
                }
            }

            if (hasGuideX)
            {
                x += bestDx;
            }

            if (hasGuideY)
            {
                y += bestDy;
            }

            DrawGuide(hasGuideX ? (double?)guideX : null, hasGuideY ? (double?)guideY : null);
        }

        /// <summary>缩放时吸附到其它分区的宽/高，并显示尺寸气泡。</summary>
        private Size ApplyResizeGuides(RegionControl region, double width, double height)
        {
            if (!GuidesEnabled() || region == null)
            {
                ClearGuides();
                return new Size(width, height);
            }

            const double tolerance = 7.0;
            double bestWidth = double.NaN;
            double bestWidthDistance = double.MaxValue;
            double bestHeight = double.NaN;
            double bestHeightDistance = double.MaxValue;

            foreach (RegionControl other in _regions)
            {
                if (other == null || ReferenceEquals(other, region))
                {
                    continue;
                }

                Rect rect = GetRegionRect(other);
                if (rect.Width <= 1.0 || rect.Height <= 1.0)
                {
                    continue;
                }

                double widthDistance = Math.Abs(rect.Width - width);
                if (widthDistance <= tolerance && widthDistance < bestWidthDistance)
                {
                    bestWidthDistance = widthDistance;
                    bestWidth = rect.Width;
                }

                double heightDistance = Math.Abs(rect.Height - height);
                if (heightDistance <= tolerance && heightDistance < bestHeightDistance)
                {
                    bestHeightDistance = heightDistance;
                    bestHeight = rect.Height;
                }
            }

            if (!double.IsNaN(bestWidth))
            {
                width = bestWidth;
            }

            if (!double.IsNaN(bestHeight))
            {
                height = bestHeight;
            }

            ShowSizeBubble(region, width, height);
            return new Size(width, height);
        }

        private void ShowSizeBubble(RegionControl region, double width, double height)
        {
            if (_guideLayer == null || region == null)
            {
                return;
            }

            if (_sizeBubble == null)
            {
                _sizeBubbleText = new TextBlock();
                _sizeBubbleText.FontSize = 12;
                _sizeBubbleText.Foreground = GlassTheme.TextPrimaryBrush;

                _sizeBubble = new Border();
                _sizeBubble.CornerRadius = new CornerRadius(6);
                _sizeBubble.Padding = new Thickness(8, 3, 8, 3);
                _sizeBubble.Background = GlassTheme.CreateBrush(220, 16, 20, 30);
                _sizeBubble.BorderBrush = GlassTheme.CreateBrush(120, 139, 226, 255);
                _sizeBubble.BorderThickness = new Thickness(1);
                _sizeBubble.IsHitTestVisible = false;
                _sizeBubble.Child = _sizeBubbleText;
                _guideLayer.Children.Add(_sizeBubble);
            }

            _sizeBubbleText.Text = ((int)Math.Round(width)).ToString() +
                " × " + ((int)Math.Round(height)).ToString();

            Rect rect = GetRegionRect(region);
            Canvas.SetLeft(_sizeBubble, rect.Left);
            Canvas.SetTop(_sizeBubble, Math.Max(0.0, rect.Bottom + 6.0));
        }

        internal static IntPtr FindDesktopShellHost()
        {
            IntPtr progman = NativeMethods.FindWindow("Progman", null);
            if (progman != IntPtr.Zero &&
                NativeMethods.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            {
                return progman;
            }

            IntPtr found = IntPtr.Zero;
            NativeMethods.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (NativeMethods.FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                {
                    found = hwnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);

            return found != IntPtr.Zero ? found : progman;
        }

        private IntPtr GetDesktopShellHost()
        {
            if (_cachedDesktopHostHwnd != IntPtr.Zero &&
                NativeMethods.IsWindow(_cachedDesktopHostHwnd) &&
                NativeMethods.FindWindowEx(_cachedDesktopHostHwnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            {
                return _cachedDesktopHostHwnd;
            }

            _cachedDesktopHostHwnd = FindDesktopShellHost();
            return _cachedDesktopHostHwnd;
        }

        internal static bool IsWindowAbove(IntPtr candidateAbove, IntPtr targetBelow)
        {
            if (candidateAbove == IntPtr.Zero ||
                targetBelow == IntPtr.Zero ||
                candidateAbove == targetBelow)
            {
                return false;
            }

            IntPtr current = NativeMethods.GetWindow(targetBelow, NativeMethods.GW_HWNDPREV);
            int guard = 0;
            while (current != IntPtr.Zero && guard < 2048)
            {
                if (current == candidateAbove)
                {
                    return true;
                }
                current = NativeMethods.GetWindow(current, NativeMethods.GW_HWNDPREV);
                guard++;
            }

            return false;
        }

        internal static bool IsTopmostWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }

            return (NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64() &
                    NativeMethods.WS_EX_TOPMOST) != 0;
        }

        private void PositionBottom()
        {
            if (_hwnd == IntPtr.Zero)
            {
                return;
            }

            _overlayRaised = false;

            const uint baseFlags = NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE |
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER;

            // 若之前临时置顶过，先解除置顶
            if (IsTopmostWindow(_hwnd))
            {
                NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_NOTOPMOST, 0, 0, 0, 0, baseFlags);
            }

            IntPtr desktopHost = GetDesktopShellHost();
            if (desktopHost == IntPtr.Zero)
            {
                NativeMethods.SetWindowPos(
                    _hwnd,
                    NativeMethods.HWND_BOTTOM,
                    0,
                    0,
                    0,
                    0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE |
                    NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOSENDCHANGING);
                return;
            }

            IntPtr insertAfter = NativeMethods.GetWindow(desktopHost, NativeMethods.GW_HWNDPREV);
            int guard = 0;
            while (insertAfter == _hwnd && guard < 64)
            {
                insertAfter = NativeMethods.GetWindow(insertAfter, NativeMethods.GW_HWNDPREV);
                guard++;
            }

            if (insertAfter == IntPtr.Zero || IsTopmostWindow(insertAfter))
            {
                // Win + D 时桌面宿主已被抬到非置顶层最顶端：
                // 瞬时置顶再解除置顶，不抢焦点且不常驻置顶，精准落在桌面正上方、任务栏之下。
                NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0, baseFlags);
                NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_NOTOPMOST, 0, 0, 0, 0, baseFlags);
                return;
            }

            // 常规状态：直接锚定在桌面宿主上方紧邻的普通窗口之下，既压在桌面之上又不挡任何应用。
            NativeMethods.SetWindowPos(_hwnd, insertAfter, 0, 0, 0, 0, baseFlags);
        }

        private void EnsureDesktopZOrder(bool force)
        {
            if (_hwnd == IntPtr.Zero || _keyboardEditing || _overlayRaised)
            {
                return;
            }

            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }

            if (NativeMethods.IsIconic(_hwnd) || !NativeMethods.IsWindowVisible(_hwnd))
            {
                NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_SHOWNOACTIVATE);
            }

            IntPtr desktopHost = GetDesktopShellHost();
            if (desktopHost == IntPtr.Zero || !IsWindowAbove(desktopHost, _hwnd))
            {
                return;
            }

            DateTime nowUtc = DateTime.UtcNow;
            if (!force && (nowUtc - _lastZOrderRecoverUtc).TotalMilliseconds < 120.0)
            {
                return;
            }

            _lastZOrderRecoverUtc = nowUtc;
            PositionBottom();
        }

        private void ScheduleDesktopZOrderCheck(int rechecks)
        {
            if (_desktopZOrderTimer == null)
            {
                _desktopZOrderTimer = new DispatcherTimer();
                _desktopZOrderTimer.Interval = TimeSpan.FromMilliseconds(70);
                _desktopZOrderTimer.Tick += DesktopZOrderTimer_Tick;
            }

            if (rechecks > _desktopZOrderRecheckRemaining)
            {
                _desktopZOrderRecheckRemaining = rechecks;
            }

            if (!_desktopZOrderTimer.IsEnabled)
            {
                _desktopZOrderTimer.Start();
            }
        }

        private void DesktopZOrderTimer_Tick(object sender, EventArgs e)
        {
            if (_desktopZOrderRecheckRemaining > 0)
            {
                _desktopZOrderRecheckRemaining--;
            }

            if (_hwnd == IntPtr.Zero)
            {
                _desktopZOrderRecheckRemaining = 0;
                if (_desktopZOrderTimer != null)
                {
                    _desktopZOrderTimer.Stop();
                }
                return;
            }

            bool fullscreen = _config.PauseInFullscreen && IsForegroundFullscreen();
            if (!fullscreen)
            {
                EnsureDesktopZOrder(false);

                IntPtr foreground = NativeMethods.GetForegroundWindow();
                IntPtr desktopHost = GetDesktopShellHost();
                if (foreground != IntPtr.Zero &&
                    foreground != _hwnd &&
                    !IsDesktopShellWindow(foreground) &&
                    !IsWindowOwnedByGhostDesk(foreground) &&
                    !_overlayRaised &&
                    _interactionRegions.Count == 0 &&
                    _primaryMovingRegion == null &&
                    !_keyboardEditing &&
                    desktopHost != IntPtr.Zero &&
                    !IsWindowAbove(desktopHost, foreground) &&
                    IsWindowAbove(_hwnd, foreground))
                {
                    PositionBottom();
                }

                if (_paused)
                {
                    SetAllRegionsHidden(false, _config.FadeSeconds);
                }
            }

            if (_desktopZOrderRecheckRemaining <= 0 && _desktopZOrderTimer != null)
            {
                _desktopZOrderTimer.Stop();
            }
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            MonitorRegionContextMenus();

            if (_config.PauseInFullscreen && IsForegroundFullscreen())
            {
                _pendingHideAtUtc.Clear();
                SetAllRegionsHidden(true, 0.04);
                UpdateTimerCadence(false, false);
                return;
            }

            EnsureDesktopZOrder(false);

            if (_paused)
            {
                _pendingHideAtUtc.Clear();
                SetAllRegionsHidden(false, _config.FadeSeconds);
                UpdateTimerCadence(false, false);
                return;
            }

            if (_interactionRegions.Count > 0)
            {
                UpdateTimerCadence(false, false);
                return;
            }

            if (_hwnd == IntPtr.Zero)
            {
                _pendingHideAtUtc.Clear();
                SetAllRegionsHidden(true, 0.0);
                UpdateTimerCadence(false, false);
                return;
            }

            DateTime nowUtc = DateTime.UtcNow;
            bool cursorOverDesktop = false;
            RegionControl hoverRegion = null;
            bool cursorMoved = false;
            if (HoverEnabled)
            {
                System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
                cursorMoved = cursor.X != _lastCursorX || cursor.Y != _lastCursorY;
                if (!cursorMoved &&
                    !_fullscreenDirty &&
                    (nowUtc - _lastDesktopProbeUtc).TotalMilliseconds < 500.0)
                {
                    cursorOverDesktop = _lastCursorOverDesktop;
                    hoverRegion = _lastHoverRegion;
                }
                else
                {
                    if (IsCursorOverDesktop(cursor))
                    {
                        cursorOverDesktop = true;
                        Point point = PointFromScreen(new Point(cursor.X, cursor.Y));
                        hoverRegion = FindRegionAt(point);
                    }
                    _lastCursorX = cursor.X;
                    _lastCursorY = cursor.Y;
                    _lastCursorOverDesktop = cursorOverDesktop;
                    _lastHoverRegion = hoverRegion;
                    _lastDesktopProbeUtc = nowUtc;
                }
            }

            foreach (RegionControl region in _regions)
            {
                if (region == hoverRegion)
                {
                    _pendingHideAtUtc.Remove(region);
                    region.SetHidden(false, _config.FadeSeconds);
                    continue;
                }

                if (region.IsHidden)
                {
                    _pendingHideAtUtc.Remove(region);
                    continue;
                }

                DateTime leaveAtUtc;
                if (!_pendingHideAtUtc.TryGetValue(region, out leaveAtUtc))
                {
                    _pendingHideAtUtc[region] = nowUtc;
                    continue;
                }

                if ((nowUtc - leaveAtUtc).TotalSeconds >= _config.IdleSeconds)
                {
                    _pendingHideAtUtc.Remove(region);
                    region.SetHidden(true, _config.FadeSeconds);
                }
            }

            UpdateTimerCadence(cursorOverDesktop, cursorMoved);
        }

        private bool AnyRegionNeedsFastTimer()
        {
            foreach (RegionControl region in _regions)
            {
                if (region != null && region.NeedsFastTimer)
                {
                    return true;
                }
            }

            return false;
        }

        private bool AnyRegionHasOpenContextMenu()
        {
            foreach (RegionControl region in _regions)
            {
                if (region != null && region.HasOpenContextMenu)
                {
                    return true;
                }
            }

            return false;
        }

        private void UpdateTimerCadence(bool cursorOverDesktop, bool cursorMoved)
        {
            if (_timer == null)
            {
                return;
            }

            double targetMilliseconds;
            if (AnyRegionHasOpenContextMenu() ||
                AnyRegionNeedsFastTimer() ||
                (!_paused && _interactionRegions.Count == 0 && cursorOverDesktop && cursorMoved))
            {
                targetMilliseconds = FastTimerMilliseconds;
            }
            else if (!_paused &&
                     _interactionRegions.Count == 0 &&
                     (cursorOverDesktop || _pendingHideAtUtc.Count > 0))
            {
                targetMilliseconds = IdleTimerMilliseconds;
            }
            else
            {
                targetMilliseconds = DeepIdleTimerMilliseconds;
            }

            if (Math.Abs(_timer.Interval.TotalMilliseconds - targetMilliseconds) > 0.5)
            {
                _timer.Interval = TimeSpan.FromMilliseconds(targetMilliseconds);
            }
        }

        private bool IsCursorOverDesktop(System.Drawing.Point cursor)
        {
            if (_hwnd == IntPtr.Zero)
            {
                return false;
            }

            NativeMethods.POINT nativePoint = new NativeMethods.POINT
            {
                X = cursor.X,
                Y = cursor.Y
            };
            IntPtr windowAtPoint = NativeMethods.WindowFromPoint(nativePoint);
            IntPtr rootAtPoint = NativeMethods.GetAncestor(windowAtPoint, NativeMethods.GA_ROOT);

            return rootAtPoint == _hwnd ||
                   windowAtPoint == _hwnd ||
                   IsDesktopShellWindow(rootAtPoint) ||
                   IsDesktopShellWindow(windowAtPoint);
        }

        private void SetAllRegionsHidden(bool hidden, double fadeSeconds)
        {
            bool anyChanged = false;
            foreach (RegionControl region in _regions)
            {
                if (region.IsHidden != hidden)
                {
                    anyChanged = true;
                }
                region.SetHidden(hidden, fadeSeconds);
            }

            // 全部收起来后把覆盖层落回桌面层，避免透明窗口压在别的程序上
            bool needsBottom = anyChanged ||
                (_overlayRaised && (_layerRestoreTimer == null || !_layerRestoreTimer.IsEnabled));
            if (hidden && needsBottom && _interactionRegions.Count == 0 && _primaryMovingRegion == null)
            {
                ScheduleOverlayBottom();
            }
        }

        private void SetRegionHidden(RegionControl region, bool hidden, double fadeSeconds)
        {
            if (region == null)
            {
                return;
            }

            region.SetHidden(hidden, fadeSeconds);
        }

        private RegionControl FindRegionAt(Point point)
        {
            for (int index = _regions.Count - 1; index >= 0; index--)
            {
                RegionControl region = _regions[index];
                double left = Canvas.GetLeft(region);
                double top = Canvas.GetTop(region);
                double width = region.ActualWidth > 0 ? region.ActualWidth : (!double.IsNaN(region.Width) && region.Width > 0 ? region.Width : region.Model.Width);
                double height = region.ActualHeight > 0 ? region.ActualHeight : (!double.IsNaN(region.Height) && region.Height > 0 ? region.Height : region.Model.Height);

                if (point.X >= left && point.X <= left + width &&
                    point.Y >= top && point.Y <= top + height)
                {
                    return region;
                }
            }

            return null;
        }

        private void MonitorRegionContextMenus()
        {
            bool leftDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_LBUTTON) & 0x8000) != 0;
            if (!leftDown)
            {
                _leftButtonWasDown = false;
                return;
            }

            if (_leftButtonWasDown)
            {
                return;
            }

            _leftButtonWasDown = true;

            System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
            NativeMethods.POINT nativePoint = new NativeMethods.POINT
            {
                X = cursor.X,
                Y = cursor.Y
            };
            IntPtr target = NativeMethods.WindowFromPoint(nativePoint);
            Point localPoint = PointFromScreen(new Point(cursor.X, cursor.Y));
            RegionControl clickedRegion = FindRegionAt(localPoint);
            if (target == IntPtr.Zero)
            {
                return;
            }

            CommitRenamesOutsideTarget(target, clickedRegion);

            RegionControl openRegion = null;
            foreach (RegionControl region in _regions)
            {
                if (region.HasOpenContextMenu)
                {
                    openRegion = region;
                    break;
                }
            }

            if (openRegion == null)
            {
                return;
            }

            if (target != _hwnd && IsWindowOwnedByGhostDesk(target))
            {
                return;
            }

            foreach (RegionControl region in _regions)
            {
                if (region.HasOpenContextMenu)
                {
                    region.CloseOpenContextMenus();
                }
            }
        }

        private void CommitRenamesOutsideTarget(IntPtr target, RegionControl clickedRegion)
        {
            if (target == IntPtr.Zero)
            {
                return;
            }

            foreach (RegionControl region in _regions)
            {
                if (!region.IsRenaming)
                {
                    continue;
                }

                if (target == _hwnd && ReferenceEquals(clickedRegion, region))
                {
                    continue;
                }

                if (target != _hwnd && IsWindowOwnedByGhostDesk(target))
                {
                    continue;
                }

                region.CommitActiveRename();
            }
        }

        private bool IsWindowOwnedByGhostDesk(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }

            if (hwnd == _hwnd)
            {
                return true;
            }

            uint processId;
            NativeMethods.GetWindowThreadProcessId(hwnd, out processId);
            return processId == CurrentProcessId;
        }

        private void RegionInteractionChanged(RegionControl region, bool active)
        {
            if (active)
            {
                _interactionRegions.Add(region);
                SetRegionHidden(region, false, _config.FadeSeconds);
            }
            else
            {
                _interactionRegions.Remove(region);
                if (_interactionRegions.Count == 0)
                {
                    ScheduleOverlayBottom();
                }
            }
        }

        private void OpenItem(DesktopItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.Path))
            {
                return;
            }

            try
            {
                if (item.Path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
                {
                    Process.Start("explorer.exe", item.Path);
                    return;
                }

                AppController.StartProcess(AppController.CreateLaunchStartInfo(item.Path));
            }
            catch (Exception ex)
            {
                if (AppController.IsElevationCancelled(ex))
                {
                    return;
                }

                MessageBox.Show("无法打开：\n" + item.Path + "\n\n" + ex.Message, "GhostDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private bool IsForegroundFullscreen()
        {
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            DateTime nowUtc = DateTime.UtcNow;

            if (!_fullscreenDirty && foreground == _cachedForegroundHwnd)
            {
                if (_cachedForegroundIgnored)
                {
                    return false;
                }

                if ((nowUtc - _lastFullscreenRectCheckUtc).TotalMilliseconds < 400.0)
                {
                    return _cachedForegroundFullscreen;
                }

                _cachedForegroundFullscreen = CheckWindowFullscreenGeometry(foreground);
                _lastFullscreenRectCheckUtc = nowUtc;
                return _cachedForegroundFullscreen;
            }

            bool ignored;
            bool fullscreen = IsWindowFullscreen(foreground, out ignored);
            _cachedForegroundHwnd = foreground;
            _cachedForegroundIgnored = ignored;
            _cachedForegroundFullscreen = fullscreen;
            _fullscreenDirty = false;
            _lastFullscreenRectCheckUtc = nowUtc;
            return fullscreen;
        }

        private bool IsWindowFullscreen(IntPtr foreground, out bool ignored)
        {
            ignored = true;
            if (foreground == IntPtr.Zero || foreground == _hwnd)
            {
                return false;
            }

            uint processId;
            NativeMethods.GetWindowThreadProcessId(foreground, out processId);
            if (processId == CurrentProcessId)
            {
                return false;
            }

            string processName = GetCachedProcessName(processId);
            if (string.Equals(processName, "explorer", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            _classNameBuilder.Length = 0;
            NativeMethods.GetClassName(foreground, _classNameBuilder, _classNameBuilder.Capacity);
            string windowClass = _classNameBuilder.ToString();
            if (windowClass == "Progman" || windowClass == "WorkerW" ||
                windowClass == "Shell_TrayWnd" || windowClass == "Shell_SecondaryTrayWnd" ||
                windowClass == "XamlExplorerHostIslandWindow")
            {
                return false;
            }

            if (IsScreenshotCaptureWindow(foreground))
            {
                return false;
            }

            ignored = false;
            IntPtr desktopHost = GetDesktopShellHost();
            if (desktopHost != IntPtr.Zero && IsWindowAbove(desktopHost, foreground))
            {
                return false;
            }

            return CheckWindowFullscreenGeometry(foreground);
        }

        private static bool CheckWindowFullscreenGeometry(IntPtr foreground)
        {
            if (foreground == IntPtr.Zero ||
                !NativeMethods.IsWindowVisible(foreground) ||
                NativeMethods.IsIconic(foreground))
            {
                return false;
            }

            NativeMethods.RECT rect;
            if (!NativeMethods.GetWindowRect(foreground, out rect))
            {
                return false;
            }

            int width = rect.Right - rect.Left;
            int height = rect.Bottom - rect.Top;
            int screenWidth = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSCREEN);
            int screenHeight = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSCREEN);
            if (width < screenWidth || height < screenHeight)
            {
                return false;
            }

            long style = NativeMethods.GetWindowLong(foreground, NativeMethods.GWL_STYLE).ToInt64();
            return (style & NativeMethods.WS_CAPTION) == 0;
        }

        private bool IsDesktopShellWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }

            _classNameBuilder.Length = 0;
            NativeMethods.GetClassName(hwnd, _classNameBuilder, _classNameBuilder.Capacity);
            string value = _classNameBuilder.ToString();
            return value == "Progman" || value == "WorkerW";
        }

        private static void ClampModel(RegionConfig model)
        {
            double left = 0.0;
            double top = 0.0;
            double right = Math.Max(left, SystemParameters.WorkArea.Width - model.Width);
            double bottom = Math.Max(top, SystemParameters.WorkArea.Height - model.Height);

            if (model.X < left)
            {
                model.X = left;
            }
            if (model.X > right)
            {
                model.X = right;
            }
            if (model.Y < top)
            {
                model.Y = top;
            }
            if (model.Y > bottom)
            {
                model.Y = bottom;
            }
        }

        private void NotifyConfigChanged()
        {
            Action handler = ConfigChanged;
            if (handler != null)
            {
                handler();
            }
        }

        private bool PersistRegionConfigChange()
        {
            if (!ConfigStore.Save(_config))
            {
                return false;
            }

            NotifyConfigChanged();
            return true;
        }

        private void PersistConfigChange()
        {
            if (ConfigStore.Save(_config))
            {
                NotifyConfigChanged();
                return;
            }

            if (string.Equals(
                    Environment.GetEnvironmentVariable(
                        "GHOSTDESK_TEST_SUPPRESS_DIALOGS"),
                    "1",
                    StringComparison.Ordinal))
            {
                return;
            }

            Exception error = ConfigStore.LastSaveError;
            MessageBox.Show(
                "配置保存失败：\n" +
                (error == null ? "未知错误。" : error.Message),
                "GhostDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}
