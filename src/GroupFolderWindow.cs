using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace GhostDesk
{
    internal class GroupFolderWindow : Window
    {
        private const double OuterShadowMargin = 14.0;
        private const double DragGhostPadding = 18.0;

        private readonly DesktopItem _group;
        private readonly Action<DesktopItem> _openCallback;
        private readonly Action<DesktopItem> _removeChildCallback;
        private readonly Action<DesktopItem> _locateCallback;
        private readonly Func<DesktopItem, bool> _restoreChildToDesktopCallback;
        private readonly Action<DesktopItem, string> _addToLaunchCallback;
        private readonly Func<List<RegionConfig>> _launchTargetsProvider;
        private readonly bool _showExtensions;
        private readonly Action _groupChangedCallback;
        private readonly Action<DesktopItem> _moveOutToRegionCallback;
        private readonly Action<string> _addFileToGroupCallback;
        private readonly Func<DesktopItem, bool> _dropExternalItemIntoGroupCallback;

        private readonly Rect _anchorScreenRect;
        private readonly Rect _parentRegionScreenRect;
        private readonly Brush _regionBackground;
        private readonly Brush _regionBorderBrush;
        private readonly Effect _regionEffect;
        private readonly bool _openedByHover;

        private Grid _rootGrid;
        private Border _outerCard;
        private Canvas _dragLayer;
        private WrapPanel _itemsHost;
        private ScrollViewer _itemsScroll;
        private TextBlock _titleText;
        private TextBox _renameBox;
        private TextBlock _countBadge;
        private TextBlock _emptyHint;

        private DesktopItemControl _draggingControl;
        private Window _dragGhostWindow;
        private Border _dragOutBadge;
        private Point _dragStartScreen;
        private Point _dragGrabOffsetScreen;
        private Point _dragGrabOffsetDip;
        private bool _dragCandidate;
        private bool _draggingActive;
        private List<DesktopItemControl> _dragPreviewOrder;
        private List<Rect> _dragSlotRects;
        private int _modalDepth;

        private DispatcherTimer _hoverWatchTimer;
        private long _outsideSinceTicks;

        internal DesktopItem GroupModel
        {
            get { return _group; }
        }

        public GroupFolderWindow(
            DesktopItem group,
            Rect anchorScreenRect,
            Rect parentRegionScreenRect,
            Brush regionBackground,
            Brush regionBorderBrush,
            Effect regionEffect,
            bool openedByHover,
            Action<DesktopItem> openCallback,
            Action<DesktopItem> removeChildCallback,
            Action<DesktopItem> locateCallback,
            Func<DesktopItem, bool> restoreChildToDesktopCallback,
            Action<DesktopItem, string> addToLaunchCallback,
            Func<List<RegionConfig>> launchTargetsProvider,
            bool showExtensions,
            Action groupChangedCallback,
            Action<DesktopItem> moveOutToRegionCallback,
            Action<string> addFileToGroupCallback,
            Func<DesktopItem, bool> dropExternalItemIntoGroupCallback)
        {
            _group = group;
            _anchorScreenRect = anchorScreenRect;
            _parentRegionScreenRect = parentRegionScreenRect;
            _regionBackground = regionBackground;
            _regionBorderBrush = regionBorderBrush;
            _regionEffect = regionEffect;
            _openedByHover = openedByHover;
            _openCallback = openCallback;
            _removeChildCallback = removeChildCallback;
            _locateCallback = locateCallback;
            _restoreChildToDesktopCallback = restoreChildToDesktopCallback;
            _addToLaunchCallback = addToLaunchCallback;
            _launchTargetsProvider = launchTargetsProvider;
            _showExtensions = showExtensions;
            _groupChangedCallback = groupChangedCallback;
            _moveOutToRegionCallback = moveOutToRegionCallback;
            _addFileToGroupCallback = addFileToGroupCallback;
            _dropExternalItemIntoGroupCallback = dropExternalItemIntoGroupCallback;

            Title = GetGroupTitle();
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = !openedByHover;
            ResizeMode = ResizeMode.NoResize;
            AllowDrop = true;

            BuildUi();
            RefreshItems();
            UpdateWindowSize();

            SourceInitialized += delegate { PositionNearAnchor(); };
            Loaded += delegate { StartHoverWatch(); };
            Closed += delegate { StopHoverWatch(); CancelChildDrag(); };
            PreviewKeyDown += Window_PreviewKeyDown;
            Deactivated += Window_Deactivated;
            DragOver += Window_DragOver;
            Drop += Window_Drop;
        }

        private string GetGroupTitle()
        {
            if (_group == null || string.IsNullOrWhiteSpace(_group.Name))
            {
                return "新分组";
            }

            return _group.Name.Trim();
        }

        private static Brush CreateFallbackGlassBrush()
        {
            LinearGradientBrush brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(72, 255, 255, 255), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(28, 24, 32, 48), 0.48));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(58, 112, 160, 222), 1.0));
            brush.Freeze();
            return brush;
        }

        private static Effect CloneDropShadow(Effect sourceEffect)
        {
            DropShadowEffect src = sourceEffect as DropShadowEffect;
            if (src != null)
            {
                return new DropShadowEffect
                {
                    Color = src.Color,
                    BlurRadius = src.BlurRadius,
                    ShadowDepth = src.ShadowDepth,
                    Opacity = src.Opacity
                };
            }

            return new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 24,
                ShadowDepth = 0,
                Opacity = 0.32
            };
        }

        private void BuildUi()
        {
            _outerCard = new Border
            {
                Margin = new Thickness(OuterShadowMargin),
                CornerRadius = new CornerRadius(16),
                Background = _regionBackground ?? CreateFallbackGlassBrush(),
                BorderBrush = _regionBorderBrush ?? new SolidColorBrush(Color.FromArgb(140, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7),
                SnapsToDevicePixels = true,
                Effect = CloneDropShadow(_regionEffect)
            };

            _rootGrid = new Grid();
            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Header matching RegionControl._header
            Border headerBar = new Border
            {
                Height = 30,
                Margin = new Thickness(0, 0, 0, 6),
                Padding = new Thickness(9, 0, 6, 0),
                Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                CornerRadius = new CornerRadius(7)
            };

            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titlePanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _titleText = new TextBlock
            {
                Text = GetGroupTitle(),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(245, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.IBeam,
                ToolTip = "点击重命名分组",
                MaxWidth = 180,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _titleText.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                BeginInlineRename();
                e.Handled = true;
            };
            titlePanel.Children.Add(_titleText);

            _renameBox = new TextBox
            {
                Text = GetGroupTitle(),
                FontSize = 12,
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(160, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(5, 1, 5, 1),
                MinWidth = 110,
                MaxWidth = 180,
                Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Center
            };
            _renameBox.KeyDown += RenameBox_KeyDown;
            _renameBox.LostKeyboardFocus += delegate { CommitInlineRename(); };
            titlePanel.Children.Add(_renameBox);

            Border editBtn = CreateHeaderIconButton("✎", "重命名分组", delegate { BeginInlineRename(); });
            editBtn.Margin = new Thickness(5, 0, 0, 0);
            titlePanel.Children.Add(editBtn);

            Grid.SetColumn(titlePanel, 0);
            header.Children.Add(titlePanel);

            Border badge = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(6, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _countBadge = new TextBlock
            {
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromArgb(225, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = _countBadge;
            Grid.SetColumn(badge, 1);
            header.Children.Add(badge);

            Border closeBtn = CreateHeaderIconButton("✕", "关闭分组 (Esc)", delegate { SafeClose(); });
            Grid.SetColumn(closeBtn, 2);
            header.Children.Add(closeBtn);

            headerBar.Child = header;
            Grid.SetRow(headerBar, 0);
            layout.Children.Add(headerBar);

            // Body
            Grid body = new Grid();
            _itemsScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0),
                Focusable = false
            };

            _itemsHost = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(2),
                Focusable = false
            };
            _itemsScroll.Content = _itemsHost;
            body.Children.Add(_itemsScroll);

            _emptyHint = new TextBlock
            {
                Text = "分组内暂无图标\n可将图标拖入此分组，或右键图标「移入分组」",
                Foreground = new SolidColorBrush(Color.FromArgb(195, 240, 246, 255)),
                FontSize = 11.5,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8),
                Visibility = Visibility.Collapsed
            };
            body.Children.Add(_emptyHint);

            Grid.SetRow(body, 1);
            layout.Children.Add(body);

            _rootGrid.Children.Add(layout);

            _dragLayer = new Canvas
            {
                IsHitTestVisible = false,
                ClipToBounds = true
            };
            _rootGrid.Children.Add(_dragLayer);

            _outerCard.Child = _rootGrid;
            Content = _outerCard;
        }

        private static Border CreateHeaderIconButton(string text, string tooltip, Action onClick)
        {
            Border btn = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(6),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock glyph = new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromArgb(225, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            btn.Child = glyph;
            btn.MouseEnter += delegate
            {
                btn.Background = new SolidColorBrush(Color.FromArgb(44, 255, 255, 255));
            };
            btn.MouseLeave += delegate
            {
                btn.Background = Brushes.Transparent;
            };
            btn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (onClick != null)
                {
                    onClick();
                }
                e.Handled = true;
            };
            return btn;
        }

        internal void BeginInlineRename()
        {
            if (_renameBox == null || _titleText == null)
            {
                return;
            }

            try
            {
                Activate();
            }
            catch
            {
            }

            _renameBox.Text = GetGroupTitle();
            _titleText.Visibility = Visibility.Collapsed;
            _renameBox.Visibility = Visibility.Visible;
            _renameBox.Focus();
            _renameBox.SelectAll();
        }

        private void CommitInlineRename()
        {
            if (_renameBox == null || _renameBox.Visibility != Visibility.Visible)
            {
                return;
            }

            string nextName = (_renameBox.Text ?? "").Trim();
            _renameBox.Visibility = Visibility.Collapsed;
            _titleText.Visibility = Visibility.Visible;

            if (!string.IsNullOrEmpty(nextName) &&
                _group != null &&
                !string.Equals(_group.Name, nextName, StringComparison.Ordinal))
            {
                _group.Name = nextName;
                _titleText.Text = nextName;
                Title = nextName;
                if (_groupChangedCallback != null)
                {
                    _groupChangedCallback();
                }
            }
        }

        private void CancelInlineRename()
        {
            if (_renameBox == null || _titleText == null)
            {
                return;
            }

            _renameBox.Visibility = Visibility.Collapsed;
            _titleText.Visibility = Visibility.Visible;
        }

        private void RenameBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitInlineRename();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CancelInlineRename();
                e.Handled = true;
            }
        }

        internal void RefreshItems()
        {
            _itemsHost.Children.Clear();
            List<DesktopItem> children = _group != null ? _group.EnsureChildren() : new List<DesktopItem>();
            _countBadge.Text = children.Count.ToString() + " 项";
            _emptyHint.Visibility = children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (DesktopItem child in children)
            {
                if (child == null || child.IsGroup)
                {
                    continue;
                }

                DesktopItemControl control = new DesktopItemControl(
                    child,
                    delegate(DesktopItem item)
                    {
                        SafeClose();
                        if (_openCallback != null)
                        {
                            _openCallback(item);
                        }
                    },
                    delegate(DesktopItem item)
                    {
                        if (_removeChildCallback != null)
                        {
                            _removeChildCallback(item);
                        }
                        RefreshAfterChildMutation();
                    },
                    _locateCallback,
                    delegate
                    {
                        RefreshItems();
                        if (_groupChangedCallback != null)
                        {
                            _groupChangedCallback();
                        }
                    },
                    delegate(DesktopItem item)
                    {
                        bool ok = _restoreChildToDesktopCallback != null && _restoreChildToDesktopCallback(item);
                        if (ok)
                        {
                            RefreshAfterChildMutation();
                        }
                        return ok;
                    },
                    _addToLaunchCallback,
                    _launchTargetsProvider,
                    _showExtensions);

                control.SetMoveOutOfGroupCallback(delegate(DesktopItem item)
                {
                    if (_moveOutToRegionCallback != null)
                    {
                        _moveOutToRegionCallback(item);
                    }
                    RefreshAfterChildMutation();
                });

                control.InteractionStarted += delegate { _modalDepth++; };
                control.InteractionEnded += delegate
                {
                    if (_modalDepth > 0)
                    {
                        _modalDepth--;
                    }
                };

                control.PreviewMouseLeftButtonDown += Child_PreviewMouseLeftButtonDown;
                control.PreviewMouseMove += Child_PreviewMouseMove;
                control.PreviewMouseLeftButtonUp += Child_PreviewMouseLeftButtonUp;
                _itemsHost.Children.Add(control);
            }
        }

        private void RefreshAfterChildMutation()
        {
            if (_group == null || _group.Children == null || _group.Children.Count <= 1)
            {
                SafeClose();
                return;
            }

            RefreshItems();
            UpdateWindowSize();
        }

        private void UpdateWindowSize()
        {
            int count = _group != null && _group.Children != null ? _group.Children.Count : 0;
            int cols = Math.Max(2, Math.Min(4, count == 0 ? 2 : count));
            int rows = count <= 0 ? 1 : (int)Math.Ceiling(count / (double)cols);
            int visibleRows = Math.Max(1, Math.Min(3, rows));
            Width = Math.Max(238, OuterShadowMargin * 2.0 + 18.0 + cols * 88.0);
            Height = OuterShadowMargin * 2.0 + 14.0 + 36.0 + 8.0 + visibleRows * 100.0;
        }

        private void GetDpiScale(out double dpiX, out double dpiY)
        {
            dpiX = 1.0;
            dpiY = 1.0;
            PresentationSource source = PresentationSource.FromVisual(this);
            if (source != null && source.CompositionTarget != null)
            {
                dpiX = source.CompositionTarget.TransformToDevice.M11;
                dpiY = source.CompositionTarget.TransformToDevice.M22;
            }
        }

        private void PositionNearAnchor()
        {
            double dpiX;
            double dpiY;
            GetDpiScale(out dpiX, out dpiY);

            double anchorCenterX = _anchorScreenRect.Left + _anchorScreenRect.Width * 0.5;
            double anchorCenterY = _anchorScreenRect.Top + _anchorScreenRect.Height * 0.5;
            System.Drawing.Point pt = new System.Drawing.Point(
                (int)Math.Round(anchorCenterX),
                (int)Math.Round(anchorCenterY));
            System.Drawing.Rectangle screenWork = System.Windows.Forms.Screen.FromPoint(pt).WorkingArea;

            double workLeft = screenWork.Left / dpiX;
            double workTop = screenWork.Top / dpiY;
            double workRight = screenWork.Right / dpiX;
            double workBottom = screenWork.Bottom / dpiY;
            double workCenterX = (workLeft + workRight) * 0.5;

            double cardW = Width - OuterShadowMargin * 2.0;
            double cardH = Height - OuterShadowMargin * 2.0;
            const double gap = 6.0;

            double regLeft = _parentRegionScreenRect.Left / dpiX;
            double regTop = _parentRegionScreenRect.Top / dpiY;
            double regRight = _parentRegionScreenRect.Right / dpiX;
            double regBottom = _parentRegionScreenRect.Bottom / dpiY;
            double regCenterX = (regLeft + regRight) * 0.5;

            double anchorTopDip = _anchorScreenRect.Top / dpiY;
            double anchorCenterXDip = anchorCenterX / dpiX;
            double alignedTop = Math.Max(workTop + 8.0,
                Math.Min(workBottom - cardH - 8.0, anchorTopDip - 36.0));

            double cardLeft;
            double cardTop = alignedTop;

            if (_parentRegionScreenRect.Width > 10 && _parentRegionScreenRect.Height > 10)
            {
                bool preferLeft = regCenterX > workCenterX;
                double leftCandidate = regLeft - gap - cardW;
                double rightCandidate = regRight + gap;

                if (preferLeft && leftCandidate >= workLeft + 8.0)
                {
                    cardLeft = leftCandidate;
                }
                else if (!preferLeft && rightCandidate + cardW <= workRight - 8.0)
                {
                    cardLeft = rightCandidate;
                }
                else if (leftCandidate >= workLeft + 8.0)
                {
                    cardLeft = leftCandidate;
                }
                else if (rightCandidate + cardW <= workRight - 8.0)
                {
                    cardLeft = rightCandidate;
                }
                else if (regBottom + gap + cardH <= workBottom - 8.0)
                {
                    cardTop = regBottom + gap;
                    cardLeft = Math.Max(workLeft + 8.0,
                        Math.Min(workRight - cardW - 8.0, anchorCenterXDip - cardW * 0.5));
                }
                else if (regTop - gap - cardH >= workTop + 8.0)
                {
                    cardTop = regTop - gap - cardH;
                    cardLeft = Math.Max(workLeft + 8.0,
                        Math.Min(workRight - cardW - 8.0, anchorCenterXDip - cardW * 0.5));
                }
                else
                {
                    cardLeft = Math.Max(workLeft + 8.0,
                        Math.Min(workRight - cardW - 8.0, anchorCenterXDip - cardW * 0.5));
                }
            }
            else
            {
                cardLeft = Math.Max(workLeft + 8.0,
                    Math.Min(workRight - cardW - 8.0, anchorCenterXDip - cardW * 0.5));
            }

            Left = cardLeft - OuterShadowMargin;
            Top = cardTop - OuterShadowMargin;
        }

        private void StartHoverWatch()
        {
            if (_hoverWatchTimer != null)
            {
                return;
            }

            _outsideSinceTicks = 0;
            _hoverWatchTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(90)
            };
            _hoverWatchTimer.Tick += HoverWatch_Tick;
            _hoverWatchTimer.Start();
        }

        private void StopHoverWatch()
        {
            if (_hoverWatchTimer != null)
            {
                _hoverWatchTimer.Stop();
                _hoverWatchTimer.Tick -= HoverWatch_Tick;
                _hoverWatchTimer = null;
            }
        }

        private void HoverWatch_Tick(object sender, EventArgs e)
        {
            if (_draggingActive ||
                _modalDepth > 0 ||
                HasAnyOpenChildMenu() ||
                (_renameBox != null && _renameBox.Visibility == Visibility.Visible))
            {
                _outsideSinceTicks = 0;
                return;
            }

            System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
            Point screenPoint = new Point(cursor.X, cursor.Y);

            bool insidePopup = !IsOutsideWindow(screenPoint, 4.0);
            bool insideParentRegion = _parentRegionScreenRect.Width > 0 &&
                screenPoint.X >= _parentRegionScreenRect.Left - 8.0 &&
                screenPoint.X <= _parentRegionScreenRect.Right + 8.0 &&
                screenPoint.Y >= _parentRegionScreenRect.Top - 8.0 &&
                screenPoint.Y <= _parentRegionScreenRect.Bottom + 8.0;

            if (insidePopup || insideParentRegion)
            {
                _outsideSinceTicks = 0;
                return;
            }

            long now = Stopwatch.GetTimestamp();
            if (_outsideSinceTicks == 0)
            {
                _outsideSinceTicks = now;
                return;
            }

            long elapsedTicks = (now - _outsideSinceTicks) * TimeSpan.TicksPerSecond / Stopwatch.Frequency;
            if (TimeSpan.FromTicks(elapsedTicks).TotalMilliseconds >= 320.0)
            {
                SafeClose();
            }
        }

        private void Child_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 1)
            {
                return;
            }

            DesktopItemControl control = sender as DesktopItemControl;
            if (control == null)
            {
                return;
            }

            _draggingControl = control;
            _dragCandidate = true;
            _draggingActive = false;
            System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
            _dragStartScreen = new Point(cursor.X, cursor.Y);
        }

        private void Child_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragCandidate && !_draggingActive)
            {
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                CancelChildDrag();
                return;
            }

            System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
            Point screenPoint = new Point(cursor.X, cursor.Y);

            if (!_draggingActive)
            {
                if (Math.Abs(screenPoint.X - _dragStartScreen.X) <= SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(screenPoint.Y - _dragStartScreen.Y) <= SystemParameters.MinimumVerticalDragDistance)
                {
                    return;
                }

                StartChildDrag(_draggingControl, screenPoint);
            }

            if (_draggingActive)
            {
                UpdateChildDrag(screenPoint);
                e.Handled = true;
            }
        }

        private void Child_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _dragCandidate = false;
            if (!_draggingActive)
            {
                _draggingControl = null;
                return;
            }

            System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
            FinishChildDrag(new Point(cursor.X, cursor.Y));
            e.Handled = true;
        }

        private void StartChildDrag(DesktopItemControl control, Point screenPoint)
        {
            if (control == null)
            {
                return;
            }

            _draggingActive = true;
            _dragCandidate = false;
            _dragSlotRects = CaptureChildSlots();
            _dragPreviewOrder = new List<DesktopItemControl>(_itemsHost.Children.Count);
            foreach (UIElement el in _itemsHost.Children)
            {
                DesktopItemControl item = el as DesktopItemControl;
                if (item != null)
                {
                    _dragPreviewOrder.Add(item);
                }
            }

            double dpiX;
            double dpiY;
            GetDpiScale(out dpiX, out dpiY);
            Point controlTopLeftScreen = control.PointToScreen(new Point(0, 0));
            _dragGrabOffsetScreen = new Point(
                screenPoint.X - controlTopLeftScreen.X,
                screenPoint.Y - controlTopLeftScreen.Y);
            _dragGrabOffsetDip = new Point(
                _dragGrabOffsetScreen.X / dpiX,
                _dragGrabOffsetScreen.Y / dpiY);

            DesktopItemControl ghost = control.CreateDragClone();
            ghost.Width = control.ActualWidth > 0 ? control.ActualWidth : 82;
            ghost.Height = control.ActualHeight > 0 ? control.ActualHeight : 94;
            ghost.Opacity = 0.96;
            ghost.IsHitTestVisible = false;
            ghost.RenderTransformOrigin = new Point(0.5, 0.5);
            ghost.RenderTransform = new ScaleTransform(1.06, 1.06);
            ghost.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 14,
                ShadowDepth = 4,
                Opacity = 0.35
            };

            _dragOutBadge = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(228, 36, 118, 228)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(140, 180, 220, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _dragOutBadge.Child = new TextBlock
            {
                Text = "↗ 松手移出分组",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            };

            StackPanel ghostHost = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(DragGhostPadding),
                IsHitTestVisible = false
            };
            ghostHost.Children.Add(ghost);
            ghostHost.Children.Add(_dragOutBadge);

            _dragGhostWindow = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                Topmost = true,
                ShowActivated = false,
                Focusable = false,
                IsHitTestVisible = false,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                Content = ghostHost
            };
            _dragGhostWindow.SourceInitialized += delegate
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(_dragGhostWindow).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        long exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
                        exStyle |= NativeMethods.WS_EX_TRANSPARENT |
                            NativeMethods.WS_EX_NOACTIVATE |
                            NativeMethods.WS_EX_TOOLWINDOW;
                        NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));
                    }
                }
                catch
                {
                }
            };

            PositionDragGhostWindow(screenPoint, dpiX, dpiY);
            _dragGhostWindow.Show();

            control.SetDragPlaceholderState(true);
            control.CaptureMouse();
        }

        private void PositionDragGhostWindow(Point screenPoint, double dpiX, double dpiY)
        {
            if (_dragGhostWindow == null)
            {
                return;
            }

            _dragGhostWindow.Left = (screenPoint.X - _dragGrabOffsetScreen.X) / dpiX - DragGhostPadding;
            _dragGhostWindow.Top = (screenPoint.Y - _dragGrabOffsetScreen.Y) / dpiY - DragGhostPadding;
        }

        private void UpdateChildDrag(Point screenPoint)
        {
            if (_dragGhostWindow == null || _draggingControl == null)
            {
                return;
            }

            double dpiX;
            double dpiY;
            GetDpiScale(out dpiX, out dpiY);
            PositionDragGhostWindow(screenPoint, dpiX, dpiY);

            bool outside = IsOutsideWindow(screenPoint, 18.0);
            if (_dragOutBadge != null)
            {
                _dragOutBadge.Visibility = outside ? Visibility.Visible : Visibility.Collapsed;
            }

            if (outside)
            {
                return;
            }

            Point hostPt = _itemsHost.PointFromScreen(screenPoint);
            Point hit = new Point(
                hostPt.X - _dragGrabOffsetDip.X + 41.0,
                hostPt.Y - _dragGrabOffsetDip.Y + 47.0);

            int currentIndex = _dragPreviewOrder.IndexOf(_draggingControl);
            int targetIndex = RegionControl.FindDragSlotIndex(_dragSlotRects, hit, currentIndex);
            if (targetIndex < 0)
            {
                targetIndex = 0;
            }
            if (targetIndex >= _dragPreviewOrder.Count)
            {
                targetIndex = _dragPreviewOrder.Count - 1;
            }

            if (targetIndex != currentIndex)
            {
                List<DesktopItemControl> next = new List<DesktopItemControl>(_dragPreviewOrder);
                next.Remove(_draggingControl);
                next.Insert(targetIndex, _draggingControl);
                _dragPreviewOrder = next;

                for (int i = 0; i < next.Count; i++)
                {
                    DesktopItemControl item = next[i];
                    int orig = _itemsHost.Children.IndexOf(item);
                    if (orig < 0 || orig >= _dragSlotRects.Count || i >= _dragSlotRects.Count)
                    {
                        continue;
                    }

                    TranslateTransform tt = item.RenderTransform as TranslateTransform;
                    if (tt == null)
                    {
                        tt = new TranslateTransform();
                        item.RenderTransform = tt;
                    }
                    tt.X = _dragSlotRects[i].X - _dragSlotRects[orig].X;
                    tt.Y = _dragSlotRects[i].Y - _dragSlotRects[orig].Y;
                }
            }
        }

        private void FinishChildDrag(Point screenPoint)
        {
            DesktopItemControl dropped = _draggingControl;
            List<DesktopItemControl> order = _dragPreviewOrder;
            bool draggedOutside = IsOutsideWindow(screenPoint, 18.0);
            CancelChildDrag();

            if (dropped == null)
            {
                return;
            }

            if (draggedOutside && _moveOutToRegionCallback != null)
            {
                _moveOutToRegionCallback(dropped.Model);
                RefreshAfterChildMutation();
                return;
            }

            if (order != null && _group != null && _group.Children != null &&
                order.Count == _group.Children.Count)
            {
                bool changed = false;
                List<DesktopItem> nextItems = new List<DesktopItem>(order.Count);
                for (int i = 0; i < order.Count; i++)
                {
                    nextItems.Add(order[i].Model);
                    if (!ReferenceEquals(order[i].Model, _group.Children[i]))
                    {
                        changed = true;
                    }
                }

                if (changed)
                {
                    _group.Children.Clear();
                    _group.Children.AddRange(nextItems);
                    RefreshItems();
                    if (_groupChangedCallback != null)
                    {
                        _groupChangedCallback();
                    }
                }
            }
        }

        private void CancelChildDrag()
        {
            _dragCandidate = false;
            _draggingActive = false;

            if (_dragGhostWindow != null)
            {
                try
                {
                    _dragGhostWindow.Close();
                }
                catch
                {
                }
                _dragGhostWindow = null;
            }
            _dragOutBadge = null;

            if (_draggingControl != null)
            {
                _draggingControl.SetDragPlaceholderState(false);
                if (_draggingControl.IsMouseCaptured)
                {
                    _draggingControl.ReleaseMouseCapture();
                }
                _draggingControl = null;
            }

            foreach (UIElement el in _itemsHost.Children)
            {
                DesktopItemControl item = el as DesktopItemControl;
                if (item != null && item.RenderTransform is TranslateTransform)
                {
                    item.RenderTransform = null;
                }
            }

            _dragPreviewOrder = null;
            _dragSlotRects = null;
        }

        private List<Rect> CaptureChildSlots()
        {
            List<Rect> rects = new List<Rect>(_itemsHost.Children.Count);
            foreach (UIElement el in _itemsHost.Children)
            {
                DesktopItemControl item = el as DesktopItemControl;
                if (item == null)
                {
                    continue;
                }

                Point tl = item.TranslatePoint(new Point(0, 0), _itemsHost);
                TranslateTransform tt = item.RenderTransform as TranslateTransform;
                if (tt != null)
                {
                    tl.X -= tt.X;
                    tl.Y -= tt.Y;
                }
                double w = item.RenderSize.Width > 0 ? item.RenderSize.Width : 82.0;
                double h = item.RenderSize.Height > 0 ? item.RenderSize.Height : 94.0;
                rects.Add(new Rect(tl.X, tl.Y, w, h));
            }
            return rects;
        }

        private bool IsOutsideWindow(Point screenPoint, double margin)
        {
            try
            {
                Point local = PointFromScreen(screenPoint);
                return local.X < -margin || local.X > ActualWidth + margin ||
                       local.Y < -margin || local.Y > ActualHeight + margin;
            }
            catch
            {
                return false;
            }
        }

        private bool HasAnyOpenChildMenu()
        {
            if (_itemsHost == null)
            {
                return false;
            }

            foreach (UIElement el in _itemsHost.Children)
            {
                DesktopItemControl item = el as DesktopItemControl;
                if (item != null && item.ContextMenu != null && item.ContextMenu.IsOpen)
                {
                    return true;
                }
            }

            return false;
        }

        private void Window_DragOver(object sender, DragEventArgs e)
        {
            RegionControl.ItemDragPayload payload =
                e.Data.GetData(RegionControl.ItemDragFormat) as RegionControl.ItemDragPayload;
            if (payload != null && payload.Item != null && !payload.Item.IsGroup)
            {
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
                return;
            }

            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
            }
        }

        private void Window_Drop(object sender, DragEventArgs e)
        {
            RegionControl.ItemDragPayload payload =
                e.Data.GetData(RegionControl.ItemDragFormat) as RegionControl.ItemDragPayload;
            if (payload != null && payload.Item != null && !payload.Item.IsGroup)
            {
                if (_dropExternalItemIntoGroupCallback != null &&
                    _dropExternalItemIntoGroupCallback(payload.Item))
                {
                    payload.Dropped = true;
                    if (payload.Source != null)
                    {
                        payload.Source.RemoveItemForRegionMove(payload.Item);
                    }
                    RefreshItems();
                    UpdateWindowSize();
                }

                e.Effects = DragDropEffects.Move;
                e.Handled = true;
                return;
            }

            if (e.Data.GetDataPresent(DataFormats.FileDrop) && _addFileToGroupCallback != null)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null)
                {
                    foreach (string file in files)
                    {
                        _addFileToGroupCallback(file);
                    }
                    RefreshItems();
                    UpdateWindowSize();
                }
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && (_renameBox == null || _renameBox.Visibility != Visibility.Visible))
            {
                SafeClose();
                e.Handled = true;
            }
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            if (_modalDepth > 0 || _draggingActive || HasAnyOpenChildMenu())
            {
                return;
            }

            CommitInlineRename();
            SafeClose();
        }

        private void SafeClose()
        {
            try
            {
                Close();
            }
            catch
            {
            }
        }
    }
}
