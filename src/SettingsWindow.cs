using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace GhostDesk
{
    internal class SettingsWindow : Window
    {
        private readonly AppConfig _config;
        private readonly DesktopWindow _desktop;
        private readonly Action<bool> _setAutoStart;
        private readonly Action _reloadApplication;
        private readonly Action _checkForUpdates;
        private readonly ScheduledTaskRunner _scheduledTasks;

        private readonly List<Button> _navButtons = new List<Button>();
        private readonly Dictionary<string, Border> _navAccentBars =
            new Dictionary<string, Border>(StringComparer.Ordinal);
        private readonly Dictionary<string, TextBlock> _navLabels =
            new Dictionary<string, TextBlock>(StringComparer.Ordinal);
        private readonly Dictionary<string, System.Windows.Shapes.Path> _navIcons =
            new Dictionary<string, System.Windows.Shapes.Path>(StringComparer.Ordinal);
        private readonly Dictionary<string, Border> _navBadgeBorders =
            new Dictionary<string, Border>(StringComparer.Ordinal);
        private readonly Dictionary<string, TextBlock> _navBadgeTexts =
            new Dictionary<string, TextBlock>(StringComparer.Ordinal);
        private readonly Dictionary<string, Border> _materialPresetCards =
            new Dictionary<string, Border>(StringComparer.Ordinal);
        private readonly Dictionary<string, TextBlock> _materialPresetBadges =
            new Dictionary<string, TextBlock>(StringComparer.Ordinal);

        private static readonly Brush WindowSurfaceBrush =
            GlassTheme.CreateBrush(246, 10, 15, 25);
        private static readonly Brush SidebarSurfaceBrush =
            GlassTheme.CreateBrush(188, 7, 11, 20);
        private static readonly Brush HeaderSurfaceBrush =
            GlassTheme.CreateBrush(112, 12, 19, 32);
        private static readonly Brush CardSurfaceBrush =
            GlassTheme.CreateBrush(146, 16, 25, 40);
        private static readonly Brush CardRaisedBrush =
            GlassTheme.CreateBrush(178, 20, 31, 49);
        private static readonly Brush CardInsetBrush =
            GlassTheme.CreateBrush(148, 9, 14, 24);
        private static readonly Brush SettingsBorderBrush =
            GlassTheme.CreateBrush(36, 255, 255, 255);
        private static readonly Brush SettingsDividerBrush =
            GlassTheme.CreateBrush(22, 255, 255, 255);
        private static readonly Brush AccentBrush =
            GlassTheme.CreateBrush(255, 139, 226, 255);
        private static readonly Brush AccentSoftBrush =
            GlassTheme.CreateBrush(38, 112, 208, 255);
        private static readonly Brush AccentBorderBrush =
            GlassTheme.CreateBrush(136, 139, 226, 255);

        private static Style _settingsCheckBoxStyle;
        private static Style _settingsSwitchStyle;
        private static Style _settingsRadioButtonStyle;
        private static Style _settingsSliderStyle;
        private static Style _settingsTextBoxStyle;
        private static ImageSource _cachedAppIcon;

        private const string IconRegionsPath =
            "M 3,3 L 10.5,3 L 10.5,10.5 L 3,10.5 Z M 13.5,3 L 21,3 L 21,8.5 L 13.5,8.5 Z M 13.5,11.5 L 21,11.5 L 21,21 L 13.5,21 Z M 3,13.5 L 10.5,13.5 L 10.5,21 L 3,21 Z";
        private const string IconAppearancePath =
            "M 12,2 L 14.3,8.7 L 21,11 L 14.3,13.3 L 12,20 L 9.7,13.3 L 3,11 L 9.7,8.7 Z M 19,2 L 19.9,4.1 L 22,5 L 19.9,5.9 L 19,8 L 18.1,5.9 L 16,5 L 18.1,4.1 Z";
        private const string IconDockPath =
            "M 3,3 L 21,3 L 21,5.2 L 3,5.2 Z M 3,18.8 L 21,18.8 L 21,21 L 3,21 Z M 4.5,7.8 L 10.5,7.8 L 10.5,16.2 L 4.5,16.2 Z M 13.5,7.8 L 19.5,7.8 L 19.5,16.2 L 13.5,16.2 Z";
        private const string IconStealthPath =
            "M 12,5 C 7,5 2.7,8.1 1,12.5 C 2.7,16.9 7,20 12,20 C 17,20 21.3,16.9 23,12.5 C 21.3,8.1 17,5 12,5 Z M 12,17 C 9.5,17 7.5,15 7.5,12.5 C 7.5,10 9.5,8 12,8 C 14.5,8 16.5,10 16.5,12.5 C 16.5,15 14.5,17 12,17 Z M 12,10 C 10.6,10 9.5,11.1 9.5,12.5 C 9.5,13.9 10.6,15 12,15 C 13.4,15 14.5,13.9 14.5,12.5 C 14.5,11.1 13.4,10 12,10 Z";
        private const string IconLaunchPath =
            "M 13,2 L 4.5,13.5 L 11.2,13.5 L 10,22 L 19.5,10.5 L 12.8,10.5 Z";
        private const string IconSchedulePath =
            "M 12,2 C 6.5,2 2,6.5 2,12 C 2,17.5 6.5,22 12,22 C 17.5,22 22,17.5 22,12 C 22,6.5 17.5,2 12,2 Z M 12,4.2 C 16.3,4.2 19.8,7.7 19.8,12 C 19.8,16.3 16.3,19.8 12,19.8 C 7.7,19.8 4.2,16.3 4.2,12 C 4.2,7.7 7.7,4.2 12,4.2 Z M 11,6.5 L 11,12.6 L 15.6,15.3 L 16.7,13.6 L 13,11.4 L 13,6.5 Z";
        private const string IconBackupPath =
            "M 4,4 L 20,4 C 21.1,4 22,4.9 22,6 L 22,18 C 22,19.1 21.1,20 20,20 L 4,20 C 2.9,20 2,19.1 2,18 L 2,6 C 2,4.9 2.9,4 4,4 Z M 4,6 L 4,11 L 20,11 L 20,6 Z M 4,13 L 4,18 L 20,18 L 20,13 Z M 6,7.5 L 8.2,7.5 L 8.2,9.5 L 6,9.5 Z M 6,14.5 L 8.2,14.5 L 8.2,16.5 L 6,16.5 Z";
        private const string IconAboutPath =
            "M 12,2 C 6.5,2 2,6.5 2,12 C 2,17.5 6.5,22 12,22 C 17.5,22 22,17.5 22,12 C 22,6.5 17.5,2 12,2 Z M 11,7 L 13,7 L 13,9.2 L 11,9.2 Z M 11,11 L 13,11 L 13,17.2 L 11,17.2 Z";
        private const string IconSearchPath =
            "M 10.5,3 C 6.4,3 3,6.4 3,10.5 C 3,14.6 6.4,18 10.5,18 C 12.3,18 13.9,17.4 15.2,16.3 L 19.6,20.7 L 21,19.3 L 16.6,14.9 C 17.5,13.6 18,12.1 18,10.5 C 18,6.4 14.6,3 10.5,3 Z M 10.5,5 C 13.5,5 16,7.5 16,10.5 C 16,13.5 13.5,16 10.5,16 C 7.5,16 5,13.5 5,10.5 C 5,7.5 7.5,5 10.5,5 Z";
        private const string NotesIconPath =
            "M526.797519 107.535155c-214.532051 0-388.451126 173.917028-388.451126 388.488988 0 214.535121 173.919075 388.453173 388.451126 388.453173 214.57503 0 388.493082-173.918052 388.493082-388.453173C915.289578 281.452183 741.371526 107.535155 526.797519 107.535155zM491.338936 200.38075l70.958098 0c31.743982 0 56.938803 26.716478 55.075363 58.402131L602.973456 503.515768c-1.714038 29.15911-25.864064 51.9113-55.075363 51.9113l-42.166355 0c-29.212322 0-53.356208-22.751167-55.067176-51.9113l-14.398942-244.732887C434.401156 227.098251 459.595978 200.38075 491.338936 200.38075zM526.819009 791.629675c-50.069349 0-90.654696-40.573067-90.654696-90.641393 0-50.070372 40.585347-90.645486 90.654696-90.645486 50.067302 0 90.654696 40.575114 90.654696 90.645486C617.473705 751.054561 576.886311 791.629675 526.819009 791.629675z";

        private static readonly bool MaterialUiEnabled = true;

        private Border _windowRoot;
        private TextBlock _pageCategory;
        private TextBlock _pageTitle;
        private TextBlock _pageSubtitle;
        private ScrollViewer _pageHost;

        private StackPanel _regionList;
        private TextBlock _regionSummaryText;
        private CheckBox _showExtensionsCheck;

        private CheckBox _enableSnapCheck;
        private CheckBox _enableGuidesCheck;
        private TextBox _edgeDockBandBox;
        private TextBox _safeTopBox;
        private TextBox _safeBottomBox;
        private TextBox _safeSideBox;
        private Slider _edgeDockBandSlider;
        private Slider _safeTopSlider;
        private Slider _safeBottomSlider;
        private Slider _safeSideSlider;
        private bool _dockSyncBusy;

        private TextBox _matOpacityBox;
        private Slider _matOpacitySlider;
        private TextBox _matTintBox;
        private Slider _matTintSlider;
        private TextBox _matBorderBox;
        private Slider _matBorderSlider;
        private TextBox _matShadowBox;
        private Slider _matShadowSlider;
        private Border _matPreviewRegion;
        private TextBlock _matPreviewTag;
        private bool _matSyncBusy;

        private Slider _hideDelaySlider;
        private TextBlock _hideDelayValue;
        private Slider _fadeSlider;
        private TextBlock _fadeValue;
        private Slider _groupHoverDelaySlider;
        private TextBlock _groupHoverDelayValue;
        private Slider _pinHoldDelaySlider;
        private TextBlock _pinHoldDelayValue;
        private RadioButton _collapseHoverButtonRadio;
        private RadioButton _collapseHoverRowRadio;
        private Border _collapseButtonCard;
        private Border _collapseRowCard;

        private CheckBox _autoStartCheck;
        private CheckBox _showHiddenFilesCheck;
        private bool _suppressVisibilityChange;

        private StackPanel _launchOverviewHost;
        private Slider _launchIntervalSlider;
        private TextBlock _launchIntervalValue;

        private StackPanel _scheduleList;
        private TextBlock _scheduleCountText;
        private string _scheduleSearchText = "";
        private string _scheduleStatusFilter = "all";
        private readonly Dictionary<string, Button> _scheduleFilterButtons =
            new Dictionary<string, Button>(StringComparer.Ordinal);

        private Slider _backupIntervalSlider;
        private TextBlock _backupIntervalValue;
        private Slider _backupCountSlider;
        private TextBlock _backupCountValue;
        private TextBlock _backupStatusText;
        private Border _backupStatusBanner;
        private StackPanel _autoBackupHost;
        private StackPanel _manualBackupHost;
        private TextBlock _autoBackupCountBadge;
        private TextBlock _manualBackupCountBadge;

        private string _currentPage = "regions";
        private bool _restoreInProgress;

        public SettingsWindow(
            AppConfig config,
            DesktopWindow desktop,
            Action<bool> setAutoStart,
            Action reloadApplication,
            Action checkForUpdates,
            ScheduledTaskRunner scheduledTasks)
        {
            _config = config;
            _desktop = desktop;
            _setAutoStart = setAutoStart;
            _reloadApplication = reloadApplication;
            _checkForUpdates = checkForUpdates;
            _scheduledTasks = scheduledTasks;

            Title = "GhostDesk 设置";
            Width = 980;
            Height = 680;
            MinWidth = 860;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            // 原生系统标准窗体：深色标题栏、最小化/最大化/关闭、可缩放、支持 Win11 分屏贴靠
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            AllowsTransparency = false;
            Background = WindowSurfaceBrush;
            FontFamily = new FontFamily("Microsoft YaHei UI");
            Foreground = GlassTheme.TextPrimaryBrush;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            ImageSource appIcon = GetApplicationIconSource();
            if (appIcon != null)
            {
                Icon = appIcon;
            }

            SourceInitialized += SettingsWindow_SourceInitialized;
            Closed += delegate
            {
                if (!_restoreInProgress && _config != null)
                {
                    ConfigStore.Save(_config);
                }
            };

            Content = BuildShell();
            Navigate("regions");
        }

        private void SettingsWindow_SourceInitialized(object sender, EventArgs e)
        {
            if (GlassTheme.EnableAcrylic(this))
            {
                _windowRoot.Background = GlassTheme.CreateBrush(196, 8, 13, 23);
            }
            else
            {
                _windowRoot.Background = WindowSurfaceBrush;
            }

            ApplyDarkTitleBar();
        }

        /// <summary>把系统原生标题栏切换为沉浸式深色模式。</summary>
        private void ApplyDarkTitleBar()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero)
                {
                    return;
                }

                int enabled = 1;
                if (NativeMethods.DwmSetWindowAttribute(hwnd, 20, ref enabled, sizeof(int)) != 0)
                {
                    NativeMethods.DwmSetWindowAttribute(hwnd, 19, ref enabled, sizeof(int));
                }
            }
            catch
            {
            }
        }

        private UIElement BuildShell()
        {
            Grid rootGrid = new Grid();
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(248) });
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border sidebar = new Border();
            sidebar.Background = SidebarSurfaceBrush;
            sidebar.BorderBrush = GlassTheme.CreateBrush(26, 255, 255, 255);
            sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
            sidebar.Child = BuildSidebar();
            Grid.SetColumn(sidebar, 0);
            rootGrid.Children.Add(sidebar);

            Grid stage = new Grid();
            stage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            stage.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border headerHost = new Border();
            headerHost.Background = HeaderSurfaceBrush;
            headerHost.BorderBrush = SettingsDividerBrush;
            headerHost.BorderThickness = new Thickness(0, 0, 0, 1);
            headerHost.Padding = new Thickness(28, 20, 28, 16);
            headerHost.Child = BuildHeader();
            Grid.SetRow(headerHost, 0);
            stage.Children.Add(headerHost);

            _pageHost = new ScrollViewer();
            _pageHost.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _pageHost.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _pageHost.Background = Brushes.Transparent;
            _pageHost.Padding = new Thickness(28, 20, 24, 26);
            _pageHost.Resources.Add(
                typeof(ScrollBar),
                RegionControl.CreateGlassScrollBarStyle());
            Grid.SetRow(_pageHost, 1);
            stage.Children.Add(_pageHost);

            Grid.SetColumn(stage, 1);
            rootGrid.Children.Add(stage);

            _windowRoot = new Border();
            _windowRoot.Background = WindowSurfaceBrush;
            _windowRoot.BorderBrush = GlassTheme.CreateBrush(32, 255, 255, 255);
            _windowRoot.BorderThickness = new Thickness(0, 1, 0, 0);
            _windowRoot.Child = rootGrid;
            return _windowRoot;
        }

        private Grid BuildHeader()
        {
            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel heading = new StackPanel();
            heading.VerticalAlignment = VerticalAlignment.Center;

            _pageCategory = GlassTheme.CreateText("桌面与视觉", 11, false);
            _pageCategory.Foreground = AccentBrush;
            _pageCategory.FontWeight = FontWeights.SemiBold;
            _pageCategory.Opacity = 0.9;
            _pageCategory.Margin = new Thickness(1, 0, 0, 3);
            heading.Children.Add(_pageCategory);

            _pageTitle = GlassTheme.CreateText("分区管理", 22, false);
            _pageTitle.FontWeight = FontWeights.Bold;
            _pageTitle.Margin = new Thickness(0, 0, 0, 4);
            heading.Children.Add(_pageTitle);

            _pageSubtitle = GlassTheme.CreateText("创建、排列与管理桌面上的玻璃收纳分区", 12.5, true);
            heading.Children.Add(_pageSubtitle);
            Grid.SetColumn(heading, 0);
            header.Children.Add(heading);

            StackPanel headerActions = new StackPanel();
            headerActions.Orientation = Orientation.Horizontal;
            headerActions.VerticalAlignment = VerticalAlignment.Center;

            Button notes = CreateIconActionButton(
                CreateNotesIcon(),
                "使用说明",
                "查看自定义图标位置、图标分组与快捷操作等使用说明",
                ShowUsageGuide);
            notes.Margin = new Thickness(0, 0, 10, 0);
            headerActions.Children.Add(notes);

            Button done = GlassTheme.CreateButton("完成", ButtonKind.Primary);
            done.MinWidth = 86;
            done.Height = 34;
            done.Click += Done_Click;
            headerActions.Children.Add(done);

            Grid.SetColumn(headerActions, 1);
            header.Children.Add(headerActions);
            return header;
        }

        private UIElement BuildSidebar()
        {
            Grid grid = new Grid();
            grid.Margin = new Thickness(14, 18, 14, 16);
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Border brandCard = new Border();
            brandCard.Padding = new Thickness(10, 8, 10, 10);
            brandCard.Margin = new Thickness(0, 0, 0, 12);
            brandCard.CornerRadius = new CornerRadius(12);
            brandCard.Background = GlassTheme.CreateBrush(18, 255, 255, 255);
            brandCard.BorderBrush = GlassTheme.CreateBrush(24, 255, 255, 255);
            brandCard.BorderThickness = new Thickness(1);

            Grid brandGrid = new Grid();
            brandGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            brandGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            UIElement logo = CreateBrandEmblem(38);
            Grid.SetColumn(logo, 0);
            brandGrid.Children.Add(logo);

            StackPanel brandText = new StackPanel();
            brandText.VerticalAlignment = VerticalAlignment.Center;
            brandText.Margin = new Thickness(11, 0, 0, 0);

            WrapPanel titleLine = new WrapPanel();
            titleLine.VerticalAlignment = VerticalAlignment.Center;

            TextBlock appName = GlassTheme.CreateText("GhostDesk", 17, false);
            appName.FontWeight = FontWeights.Bold;
            appName.VerticalAlignment = VerticalAlignment.Center;
            titleLine.Children.Add(appName);

            Border verBadge = CreatePillBadge(
                "v" + AppInfo.Version,
                GlassTheme.CreateBrush(34, 112, 208, 255),
                GlassTheme.CreateBrush(78, 139, 226, 255),
                AccentBrush);
            verBadge.Margin = new Thickness(7, 1, 0, 0);
            titleLine.Children.Add(verBadge);
            brandText.Children.Add(titleLine);

            TextBlock tagline = GlassTheme.CreateText("桌面玻璃分区收纳", 11.5, true);
            tagline.Margin = new Thickness(0, 2, 0, 0);
            tagline.Opacity = 0.78;
            brandText.Children.Add(tagline);

            Grid.SetColumn(brandText, 1);
            brandGrid.Children.Add(brandText);
            brandCard.Child = brandGrid;
            Grid.SetRow(brandCard, 0);
            grid.Children.Add(brandCard);

            ScrollViewer navScroll = new ScrollViewer();
            navScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            navScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            navScroll.Background = Brushes.Transparent;

            StackPanel nav = new StackPanel();
            nav.Children.Add(CreateNavGroupLabel("桌面与视觉", true));
            nav.Children.Add(CreateNavButton("分区管理", "regions", IconRegionsPath, true));
            nav.Children.Add(CreateNavButton("外观材质", "appearance", IconAppearancePath, false));
            nav.Children.Add(CreateNavButton("贴边与磁吸", "dock", IconDockPath, false));
            nav.Children.Add(CreateNavButton("隐身与交互", "settings", IconStealthPath, false));

            nav.Children.Add(CreateNavGroupLabel("效率与自动化", false));
            nav.Children.Add(CreateNavButton("一键启动", "launch", IconLaunchPath, true));
            nav.Children.Add(CreateNavButton("定时启动", "schedule", IconSchedulePath, true));

            nav.Children.Add(CreateNavGroupLabel("系统与维护", false));
            nav.Children.Add(CreateNavButton("数据与备份", "advanced", IconBackupPath, false));
            nav.Children.Add(CreateNavButton("关于软件", "about", IconAboutPath, false));

            navScroll.Content = nav;
            Grid.SetRow(navScroll, 1);
            grid.Children.Add(navScroll);

            Border quickSwitchCard = new Border();
            quickSwitchCard.Margin = new Thickness(0, 12, 0, 0);
            quickSwitchCard.Padding = new Thickness(12, 10, 12, 10);
            quickSwitchCard.CornerRadius = new CornerRadius(12);
            quickSwitchCard.Background = GlassTheme.CreateBrush(120, 14, 22, 36);
            quickSwitchCard.BorderBrush = SettingsBorderBrush;
            quickSwitchCard.BorderThickness = new Thickness(1);

            StackPanel footerStack = new StackPanel();

            _showHiddenFilesCheck = CreateSwitch(_config != null && _config.ShowHiddenFiles, ShowHiddenFiles_Changed);
            footerStack.Children.Add(CreateCompactSidebarToggleRow(
                "显示隐藏文件",
                "临时半透明查看收纳图标",
                _showHiddenFilesCheck));

            Border footerDivider = new Border();
            footerDivider.Height = 1;
            footerDivider.Background = SettingsDividerBrush;
            footerDivider.Margin = new Thickness(0, 8, 0, 8);
            footerStack.Children.Add(footerDivider);

            _autoStartCheck = CreateSwitch(_config != null && _config.AutoStart, AutoStart_Changed);
            footerStack.Children.Add(CreateCompactSidebarToggleRow(
                "开机自动启动",
                "登录系统后静默驻留托盘",
                _autoStartCheck));

            quickSwitchCard.Child = footerStack;
            Grid.SetRow(quickSwitchCard, 2);
            grid.Children.Add(quickSwitchCard);

            RefreshNavBadges();
            return grid;
        }

        private static ImageSource GetApplicationIconSource()
        {
            if (_cachedAppIcon != null)
            {
                return _cachedAppIcon;
            }

            // 1. 优先尝试读取旁路或上级 assets\GhostDesk.ico 中的最高分辨率帧（256x256）
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string[] candidates = new string[]
                {
                    Path.Combine(baseDir, "assets\\GhostDesk.ico"),
                    Path.Combine(baseDir, "..\\assets\\GhostDesk.ico"),
                    Path.Combine(baseDir, "..\\..\\assets\\GhostDesk.ico")
                };

                for (int i = 0; i < candidates.Length; i++)
                {
                    string candidate = Path.GetFullPath(candidates[i]);
                    if (!File.Exists(candidate))
                    {
                        continue;
                    }

                    IconBitmapDecoder decoder = new IconBitmapDecoder(
                        new Uri(candidate, UriKind.Absolute),
                        BitmapCreateOptions.PreservePixelFormat,
                        BitmapCacheOption.OnLoad);
                    BitmapFrame best = null;
                    int bestWidth = 0;
                    for (int f = 0; f < decoder.Frames.Count; f++)
                    {
                        BitmapFrame frame = decoder.Frames[f];
                        if (frame != null && frame.PixelWidth > bestWidth)
                        {
                            best = frame;
                            bestWidth = frame.PixelWidth;
                        }
                    }

                    if (best != null)
                    {
                        if (best.CanFreeze)
                        {
                            best.Freeze();
                        }
                        _cachedAppIcon = best;
                        return _cachedAppIcon;
                    }
                }
            }
            catch
            {
            }

            // 2. 安装版/独立 exe：通过 Shell 图像工厂直接从当前 exe 提取高清 256x256 嵌入图标
            try
            {
                System.Reflection.Assembly entry = System.Reflection.Assembly.GetEntryAssembly();
                string exePath = entry != null ? entry.Location : null;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    Guid factoryGuid = new Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B");
                    NativeMethods.IShellItemImageFactory factory;
                    NativeMethods.SHCreateItemFromParsingName(
                        exePath,
                        IntPtr.Zero,
                        ref factoryGuid,
                        out factory);
                    if (factory != null)
                    {
                        IntPtr hBitmap;
                        factory.GetImage(
                            new NativeMethods.SIZE(256, 256),
                            NativeMethods.SIIGBF_BIGGERSIZEOK | NativeMethods.SIIGBF_ICONONLY,
                            out hBitmap);
                        if (hBitmap != IntPtr.Zero)
                        {
                            try
                            {
                                BitmapSource shellBmp = Imaging.CreateBitmapSourceFromHBitmap(
                                    hBitmap,
                                    IntPtr.Zero,
                                    Int32Rect.Empty,
                                    BitmapSizeOptions.FromEmptyOptions());
                                if (shellBmp.CanFreeze)
                                {
                                    shellBmp.Freeze();
                                }
                                _cachedAppIcon = shellBmp;
                                return _cachedAppIcon;
                            }
                            finally
                            {
                                NativeMethods.DeleteObject(hBitmap);
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            // 3. 兜底：ExtractAssociatedIcon
            try
            {
                System.Reflection.Assembly entry = System.Reflection.Assembly.GetEntryAssembly();
                string exePath = entry != null ? entry.Location : null;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    using (System.Drawing.Icon assoc = System.Drawing.Icon.ExtractAssociatedIcon(exePath))
                    {
                        if (assoc != null)
                        {
                            BitmapSource fallbackBmp = Imaging.CreateBitmapSourceFromHIcon(
                                assoc.Handle,
                                Int32Rect.Empty,
                                BitmapSizeOptions.FromEmptyOptions());
                            if (fallbackBmp.CanFreeze)
                            {
                                fallbackBmp.Freeze();
                            }
                            _cachedAppIcon = fallbackBmp;
                            return _cachedAppIcon;
                        }
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private static UIElement CreateBrandEmblem(double size)
        {
            ImageSource iconSource = GetApplicationIconSource();
            if (iconSource != null)
            {
                Image img = new Image();
                img.Width = size;
                img.Height = size;
                img.Source = iconSource;
                img.Stretch = Stretch.Uniform;
                img.SnapsToDevicePixels = true;
                img.UseLayoutRounding = true;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                img.Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = Math.Max(8, size * 0.22),
                    ShadowDepth = 2,
                    Opacity = 0.35
                };
                return img;
            }

            Border emblem = new Border();
            emblem.Width = size;
            emblem.Height = size;
            emblem.CornerRadius = new CornerRadius(Math.Round(size * 0.28));

            LinearGradientBrush bg = new LinearGradientBrush();
            bg.StartPoint = new Point(0, 0);
            bg.EndPoint = new Point(1, 1);
            bg.GradientStops.Add(new GradientStop(Color.FromArgb(220, 56, 152, 236), 0.0));
            bg.GradientStops.Add(new GradientStop(Color.FromArgb(190, 28, 72, 138), 1.0));
            emblem.Background = bg;
            emblem.BorderBrush = GlassTheme.CreateBrush(140, 175, 232, 255);
            emblem.BorderThickness = new Thickness(1);

            double innerW = Math.Round(size * 0.56);
            double innerH = Math.Round(size * 0.50);
            Grid glyph = new Grid();
            glyph.Width = innerW;
            glyph.Height = innerH;
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;

            Border topBar = new Border();
            topBar.Height = Math.Max(4, Math.Round(innerH * 0.30));
            topBar.VerticalAlignment = VerticalAlignment.Top;
            topBar.CornerRadius = new CornerRadius(2);
            topBar.Background = GlassTheme.CreateBrush(245, 246, 252, 255);
            glyph.Children.Add(topBar);

            Border leftTile = new Border();
            leftTile.Width = Math.Max(6, Math.Round(innerW * 0.46));
            leftTile.Height = Math.Max(6, Math.Round(innerH * 0.54));
            leftTile.HorizontalAlignment = HorizontalAlignment.Left;
            leftTile.VerticalAlignment = VerticalAlignment.Bottom;
            leftTile.CornerRadius = new CornerRadius(2);
            leftTile.Background = GlassTheme.CreateBrush(205, 210, 240, 255);
            glyph.Children.Add(leftTile);

            Border rightTile = new Border();
            rightTile.Width = Math.Max(6, Math.Round(innerW * 0.42));
            rightTile.Height = Math.Max(6, Math.Round(innerH * 0.54));
            rightTile.HorizontalAlignment = HorizontalAlignment.Right;
            rightTile.VerticalAlignment = VerticalAlignment.Bottom;
            rightTile.CornerRadius = new CornerRadius(2);
            rightTile.Background = GlassTheme.CreateBrush(150, 184, 232, 255);
            glyph.Children.Add(rightTile);

            emblem.Child = glyph;
            return emblem;
        }

        private static TextBlock CreateNavGroupLabel(string text, bool first)
        {
            TextBlock label = GlassTheme.CreateText(text, 11, true);
            label.FontWeight = FontWeights.SemiBold;
            label.Opacity = 0.62;
            label.Margin = new Thickness(10, first ? 2 : 12, 0, 5);
            return label;
        }

        private Button CreateNavButton(string text, string tag, string iconPath, bool hasBadge)
        {
            Button button = GlassTheme.CreateButton(string.Empty, ButtonKind.Ghost);
            button.Tag = tag;
            button.Height = 38;
            button.MinWidth = 0;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new Thickness(0);
            button.Margin = new Thickness(0, 0, 0, 3);
            button.Background = Brushes.Transparent;
            button.BorderBrush = Brushes.Transparent;
            button.BorderThickness = new Thickness(1);

            Grid content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border accent = new Border();
            accent.Width = 3;
            accent.Height = 16;
            accent.Margin = new Thickness(1, 0, 0, 0);
            accent.HorizontalAlignment = HorizontalAlignment.Left;
            accent.VerticalAlignment = VerticalAlignment.Center;
            accent.CornerRadius = new CornerRadius(1.5);
            accent.Background = Brushes.Transparent;
            Grid.SetColumn(accent, 0);
            content.Children.Add(accent);

            System.Windows.Shapes.Path icon = CreateVectorIcon(iconPath, 15, GlassTheme.TextSecondaryBrush);
            Grid.SetColumn(icon, 1);
            content.Children.Add(icon);

            TextBlock label = GlassTheme.CreateText(text, 13, true);
            label.Margin = new Thickness(2, 0, 6, 0);
            label.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(label, 2);
            content.Children.Add(label);

            if (hasBadge)
            {
                Border badge = new Border();
                badge.Padding = new Thickness(6, 1, 6, 1);
                badge.Margin = new Thickness(0, 0, 10, 0);
                badge.CornerRadius = new CornerRadius(8);
                badge.Background = GlassTheme.CreateBrush(26, 255, 255, 255);
                badge.BorderBrush = GlassTheme.CreateBrush(36, 255, 255, 255);
                badge.BorderThickness = new Thickness(1);
                badge.VerticalAlignment = VerticalAlignment.Center;
                badge.Visibility = Visibility.Collapsed;

                TextBlock badgeText = GlassTheme.CreateText("0", 10.5, true);
                badgeText.FontWeight = FontWeights.SemiBold;
                badge.Child = badgeText;

                Grid.SetColumn(badge, 3);
                content.Children.Add(badge);
                _navBadgeBorders[tag] = badge;
                _navBadgeTexts[tag] = badgeText;
            }

            button.Content = content;
            _navAccentBars[tag] = accent;
            _navIcons[tag] = icon;
            _navLabels[tag] = label;
            button.Click += NavButton_Click;
            _navButtons.Add(button);
            return button;
        }

        private static Grid CreateCompactSidebarToggleRow(string title, string subtitle, CheckBox toggle)
        {
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel textStack = new StackPanel();
            textStack.VerticalAlignment = VerticalAlignment.Center;
            textStack.Margin = new Thickness(0, 0, 8, 0);

            TextBlock titleBlock = GlassTheme.CreateText(title, 12.5, false);
            titleBlock.FontWeight = FontWeights.SemiBold;
            textStack.Children.Add(titleBlock);

            TextBlock subBlock = GlassTheme.CreateText(subtitle, 10.5, true);
            subBlock.Opacity = 0.72;
            subBlock.Margin = new Thickness(0, 1, 0, 0);
            subBlock.TextTrimming = TextTrimming.CharacterEllipsis;
            textStack.Children.Add(subBlock);

            Grid.SetColumn(textStack, 0);
            row.Children.Add(textStack);

            toggle.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(toggle, 1);
            row.Children.Add(toggle);
            return row;
        }

        private void RefreshNavBadges()
        {
            int regionCount = (_config != null && _config.Regions != null) ? _config.Regions.Count : 0;
            SetNavBadge("regions", regionCount);

            int launchTotal = 0;
            if (_config != null && _config.Regions != null)
            {
                for (int i = 0; i < _config.Regions.Count; i++)
                {
                    RegionConfig r = _config.Regions[i];
                    if (r != null)
                    {
                        launchTotal += r.GetValidLaunchItemCount();
                    }
                }
            }
            SetNavBadge("launch", launchTotal);

            int scheduleCount = (_config != null && _config.ScheduledTasks != null)
                ? _config.ScheduledTasks.Count
                : 0;
            SetNavBadge("schedule", scheduleCount);
        }

        private void SetNavBadge(string tag, int count)
        {
            Border badge;
            TextBlock text;
            if (!_navBadgeBorders.TryGetValue(tag, out badge) ||
                !_navBadgeTexts.TryGetValue(tag, out text))
            {
                return;
            }

            if (count <= 0)
            {
                badge.Visibility = Visibility.Collapsed;
                return;
            }

            text.Text = count.ToString();
            badge.Visibility = Visibility.Visible;
        }

        private void NavButton_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            if (button != null && button.Tag is string)
            {
                Navigate((string)button.Tag);
            }
        }

        internal void Navigate(string page)
        {
            _currentPage = page;
            RefreshNavBadges();

            foreach (Button button in _navButtons)
            {
                string tag = (string)button.Tag;
                bool active = string.Equals(tag, page, StringComparison.Ordinal);
                button.Background = active ? AccentSoftBrush : Brushes.Transparent;
                button.BorderBrush = active
                    ? GlassTheme.CreateBrush(64, 139, 226, 255)
                    : Brushes.Transparent;

                Border accent;
                if (_navAccentBars.TryGetValue(tag, out accent))
                {
                    accent.Background = active ? AccentBrush : Brushes.Transparent;
                }

                System.Windows.Shapes.Path icon;
                if (_navIcons.TryGetValue(tag, out icon))
                {
                    icon.Fill = active ? AccentBrush : GlassTheme.TextSecondaryBrush;
                }

                TextBlock label;
                if (_navLabels.TryGetValue(tag, out label))
                {
                    label.Foreground = active ? GlassTheme.TextPrimaryBrush : GlassTheme.TextSecondaryBrush;
                    label.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                }
            }

            if (_pageHost != null)
            {
                _pageHost.ScrollToTop();
            }

            if (string.Equals(page, "regions", StringComparison.Ordinal))
            {
                _pageCategory.Text = "桌面与视觉";
                _pageTitle.Text = "分区管理";
                _pageSubtitle.Text = "新建、查看与管理桌面上的收纳分区，调整单分区材质或还原位置";
                _pageHost.Content = WrapPageContainer(BuildRegionsPage());
            }
            else if (string.Equals(page, "appearance", StringComparison.Ordinal))
            {
                _pageCategory.Text = "桌面与视觉";
                _pageTitle.Text = "外观材质";
                _pageSubtitle.Text = "定制全局玻璃质感、通透度、底色深浅与高光投影效果";
                _pageHost.Content = WrapPageContainer(BuildAppearancePage());
            }
            else if (string.Equals(page, "dock", StringComparison.Ordinal))
            {
                _pageCategory.Text = "桌面与视觉";
                _pageTitle.Text = "贴边与磁吸";
                _pageSubtitle.Text = "配置分区边缘磁吸对齐、对齐参考线以及屏幕四边贴靠灵敏度与安全留白";
                _pageHost.Content = WrapPageContainer(BuildDockPage());
            }
            else if (string.Equals(page, "settings", StringComparison.Ordinal))
            {
                _pageCategory.Text = "桌面与视觉";
                _pageTitle.Text = "隐身与交互";
                _pageSubtitle.Text = "控制光标离开后的延迟隐身节奏、淡入淡出时长与窄条悬停展开方式";
                _pageHost.Content = WrapPageContainer(BuildSettingsPage());
            }
            else if (string.Equals(page, "launch", StringComparison.Ordinal))
            {
                _pageCategory.Text = "效率与自动化";
                _pageTitle.Text = "一键启动";
                _pageSubtitle.Text = "把常用软件或工作流绑定到分区，一次点击按设定间隔有序启动";
                _pageHost.Content = WrapPageContainer(BuildLaunchPage());
            }
            else if (string.Equals(page, "schedule", StringComparison.Ordinal))
            {
                _pageCategory.Text = "效率与自动化";
                _pageTitle.Text = "定时启动";
                _pageSubtitle.Text = "按指定日期、每日、每周或固定间隔自动启动程序、文件、网页或关机";
                _pageHost.Content = WrapPageContainer(BuildSchedulePage());
            }
            else if (string.Equals(page, "advanced", StringComparison.Ordinal))
            {
                _pageCategory.Text = "系统与维护";
                _pageTitle.Text = "数据与备份";
                _pageSubtitle.Text = "管理本地配置目录、自动快照策略与手动备份恢复";
                _pageHost.Content = WrapPageContainer(BuildAdvancedPage());
            }
            else
            {
                _pageCategory.Text = "系统与维护";
                _pageTitle.Text = "关于软件";
                _pageSubtitle.Text = "版本信息、收纳安全承诺、更新检查与支持作者";
                _pageHost.Content = WrapPageContainer(BuildAboutPage());
            }
        }

        private static FrameworkElement WrapPageContainer(UIElement child)
        {
            Border host = new Border();
            host.MaxWidth = 880;
            host.HorizontalAlignment = HorizontalAlignment.Stretch;
            host.Margin = new Thickness(0, 0, 4, 0);
            host.Child = child;
            return host;
        }

        // =====================================================================
        // 1. 分区管理页 (regions)
        // =====================================================================

        private UIElement BuildRegionsPage()
        {
            StackPanel page = new StackPanel();

            // 顶部统计与快捷新建横幅卡
            Border heroCard = CreateSectionCard(new Thickness(0, 0, 0, 14), new Thickness(18, 16, 18, 16));
            LinearGradientBrush heroBg = new LinearGradientBrush();
            heroBg.StartPoint = new Point(0, 0);
            heroBg.EndPoint = new Point(1, 1);
            heroBg.GradientStops.Add(new GradientStop(Color.FromArgb(168, 20, 36, 58), 0.0));
            heroBg.GradientStops.Add(new GradientStop(Color.FromArgb(152, 15, 24, 39), 1.0));
            heroCard.Background = heroBg;
            heroCard.BorderBrush = GlassTheme.CreateBrush(56, 139, 226, 255);

            Grid heroGrid = new Grid();
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel heroInfo = new StackPanel();
            heroInfo.VerticalAlignment = VerticalAlignment.Center;
            heroInfo.Margin = new Thickness(0, 0, 16, 0);

            _regionSummaryText = GlassTheme.CreateText(BuildRegionSummaryString(), 15, false);
            _regionSummaryText.FontWeight = FontWeights.SemiBold;
            heroInfo.Children.Add(_regionSummaryText);

            TextBlock heroHint = GlassTheme.CreateText(
                "将桌面图标直接拖入分区即可原地隐藏收纳；双击分区标题可重命名，拖到屏幕四边可自动贴靠收起。",
                12,
                true);
            heroHint.TextWrapping = TextWrapping.Wrap;
            heroHint.Margin = new Thickness(0, 5, 0, 0);
            heroInfo.Children.Add(heroHint);
            Grid.SetColumn(heroInfo, 0);
            heroGrid.Children.Add(heroInfo);

            Button addBtn = GlassTheme.CreateButton("+ 新建空白分区", ButtonKind.Primary);
            addBtn.Height = 36;
            addBtn.Padding = new Thickness(18, 0, 18, 0);
            addBtn.VerticalAlignment = VerticalAlignment.Center;
            addBtn.Click += AddRegion_Click;
            Grid.SetColumn(addBtn, 1);
            heroGrid.Children.Add(addBtn);

            heroCard.Child = heroGrid;
            page.Children.Add(heroCard);

            // 分区显示选项卡片
            Border displayCard = CreateSectionCard(new Thickness(0, 0, 0, 14), new Thickness(18, 14, 18, 14));
            _showExtensionsCheck = CreateSwitch(AreAllRegionsShowingExtensions(), ShowExtensions_Changed);
            _showExtensionsCheck.IsEnabled = _config.Regions != null && _config.Regions.Count > 0;
            displayCard.Child = CreateSettingToggleRow(
                "显示分区内文件扩展名",
                "统一控制所有分区中的文件图标是否展示 .txt、.bat、.pdf 等后缀名（也可在单个分区右键单独切换）",
                _showExtensionsCheck);
            page.Children.Add(displayCard);

            // 分区列表卡片
            Border listSection = CreateSectionCard(new Thickness(0), new Thickness(18, 16, 18, 14));
            StackPanel listWrap = new StackPanel();

            Grid listHeader = new Grid();
            listHeader.Margin = new Thickness(0, 0, 0, 12);
            listHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            listHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel listTitleStack = new StackPanel();
            TextBlock listTitle = GlassTheme.CreateText("已创建的桌面分区", 14, false);
            listTitle.FontWeight = FontWeights.SemiBold;
            listTitleStack.Children.Add(listTitle);

            TextBlock listSub = GlassTheme.CreateText(
                "可针对单个分区微调独立材质、将跑偏的分区重置回屏幕中央，或解除分区并恢复图标显示",
                11.5,
                true);
            listSub.Margin = new Thickness(0, 3, 0, 0);
            listSub.TextWrapping = TextWrapping.Wrap;
            listTitleStack.Children.Add(listSub);
            Grid.SetColumn(listTitleStack, 0);
            listHeader.Children.Add(listTitleStack);

            Button goAppearance = GlassTheme.CreateButton("全局材质与贴边...", ButtonKind.Ghost);
            goAppearance.Height = 30;
            goAppearance.FontSize = 12;
            goAppearance.Padding = new Thickness(12, 0, 12, 0);
            goAppearance.VerticalAlignment = VerticalAlignment.Center;
            goAppearance.Click += delegate { Navigate("appearance"); };
            Grid.SetColumn(goAppearance, 1);
            listHeader.Children.Add(goAppearance);

            listWrap.Children.Add(listHeader);

            _regionList = new StackPanel();
            listWrap.Children.Add(_regionList);
            listSection.Child = listWrap;
            page.Children.Add(listSection);

            RefreshRegionList();
            return page;
        }

        private string BuildRegionSummaryString()
        {
            int regions = (_config != null && _config.Regions != null) ? _config.Regions.Count : 0;
            int totalItems = 0;
            int collapsedCount = 0;
            if (_config != null && _config.Regions != null)
            {
                for (int i = 0; i < _config.Regions.Count; i++)
                {
                    RegionConfig r = _config.Regions[i];
                    if (r == null)
                    {
                        continue;
                    }
                    totalItems += r.CountLeafItems();
                    if (r.Collapsed)
                    {
                        collapsedCount++;
                    }
                }
            }

            string text = "当前共 " + regions.ToString() + " 个桌面分区 · 已收纳 " + totalItems.ToString() + " 个项目";
            if (collapsedCount > 0)
            {
                text += " · " + collapsedCount.ToString() + " 个处于窄条收起状态";
            }
            return text;
        }

        private void RefreshRegionList()
        {
            RefreshNavBadges();
            if (_regionSummaryText != null)
            {
                _regionSummaryText.Text = BuildRegionSummaryString();
            }

            if (_regionList == null)
            {
                return;
            }

            _regionList.Children.Clear();
            if (_config.Regions == null || _config.Regions.Count == 0)
            {
                _regionList.Children.Add(CreateEmptyStateBox(
                    "还没有任何桌面分区",
                    "点击上方「+ 新建空白分区」在屏幕中央创建一个新玻璃收纳区。"));
                return;
            }

            for (int i = 0; i < _config.Regions.Count; i++)
            {
                RegionConfig region = _config.Regions[i];
                if (region != null)
                {
                    _regionList.Children.Add(BuildRegionCard(region, i + 1));
                }
            }
        }

        private UIElement BuildRegionCard(RegionConfig region, int index)
        {
            Border card = new Border();
            card.Margin = new Thickness(0, 0, 0, 8);
            card.Padding = new Thickness(14, 12, 14, 12);
            card.Background = CardInsetBrush;
            card.BorderBrush = SettingsBorderBrush;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(11);

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(CreateRegionGlyph());

            StackPanel info = new StackPanel();
            info.VerticalAlignment = VerticalAlignment.Center;
            info.Margin = new Thickness(13, 0, 12, 0);

            WrapPanel titleRow = new WrapPanel();
            titleRow.VerticalAlignment = VerticalAlignment.Center;

            TextBlock name = GlassTheme.CreateText(
                string.IsNullOrWhiteSpace(region.Name) ? "新分区" : region.Name,
                14.5,
                false);
            name.FontWeight = FontWeights.SemiBold;
            name.VerticalAlignment = VerticalAlignment.Center;
            name.Margin = new Thickness(0, 0, 8, 0);
            titleRow.Children.Add(name);

            string dockText = DescribeRegionDock(region);
            Border dockBadge = CreatePillBadge(
                dockText,
                GlassTheme.CreateBrush(28, 112, 208, 255),
                GlassTheme.CreateBrush(58, 139, 226, 255),
                GlassTheme.TextPrimaryBrush);
            dockBadge.Margin = new Thickness(0, 2, 6, 2);
            titleRow.Children.Add(dockBadge);

            if (region.Collapsed)
            {
                Border collapsedBadge = CreatePillBadge(
                    "窄条收起",
                    GlassTheme.CreateBrush(28, 255, 196, 88),
                    GlassTheme.CreateBrush(64, 255, 206, 112),
                    GlassTheme.CreateBrush(255, 255, 226, 168));
                collapsedBadge.Margin = new Thickness(0, 2, 6, 2);
                titleRow.Children.Add(collapsedBadge);
            }

            if (HasCustomRegionMaterial(region))
            {
                Border matBadge = CreatePillBadge(
                    "独立材质",
                    GlassTheme.CreateBrush(28, 168, 132, 255),
                    GlassTheme.CreateBrush(64, 186, 156, 255),
                    GlassTheme.CreateBrush(255, 226, 214, 255));
                matBadge.Margin = new Thickness(0, 2, 6, 2);
                titleRow.Children.Add(matBadge);
            }

            int pinnedCount = 0;
            if (region.Items != null)
            {
                for (int i = 0; i < region.Items.Count; i++)
                {
                    if (region.Items[i] != null && region.Items[i].HasCustomPosition)
                    {
                        pinnedCount++;
                    }
                }
            }

            if (region.IsFreeLayout)
            {
                Border layoutBadge = CreatePillBadge(
                    "固定摆放",
                    GlassTheme.CreateBrush(28, 86, 196, 255),
                    GlassTheme.CreateBrush(68, 118, 214, 255),
                    GlassTheme.CreateBrush(255, 196, 234, 255));
                layoutBadge.Margin = new Thickness(0, 2, 0, 2);
                titleRow.Children.Add(layoutBadge);
            }
            else if (pinnedCount > 0)
            {
                Border pinnedBadge = CreatePillBadge(
                    "已固定 " + pinnedCount.ToString() + " 项",
                    GlassTheme.CreateBrush(28, 86, 196, 255),
                    GlassTheme.CreateBrush(68, 118, 214, 255),
                    GlassTheme.CreateBrush(255, 196, 234, 255));
                pinnedBadge.Margin = new Thickness(0, 2, 0, 2);
                titleRow.Children.Add(pinnedBadge);
            }

            info.Children.Add(titleRow);

            int itemCount = region.CountLeafItems();
            int groupCount = region.CountGroups();
            int launchCount = region.GetValidLaunchItemCount();
            string metaText = "#" + index.ToString() +
                "  ·  " + itemCount.ToString() + " 个图标" +
                (groupCount > 0 ? ("（含 " + groupCount.ToString() + " 个分组）") : "") +
                (launchCount > 0 ? ("  ·  " + launchCount.ToString() + " 个启动项") : "") +
                "  ·  " + ((int)Math.Round(region.Width)).ToString() + " × " +
                ((int)Math.Round(region.Height)).ToString();

            TextBlock meta = GlassTheme.CreateText(metaText, 11.5, true);
            meta.Margin = new Thickness(0, 5, 0, 0);
            meta.TextTrimming = TextTrimming.CharacterEllipsis;
            info.Children.Add(meta);
            Grid.SetColumn(info, 1);
            row.Children.Add(info);

            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.VerticalAlignment = VerticalAlignment.Center;

            if (MaterialUiEnabled)
            {
                Button matBtn = CreateCompactButton("独立材质", ButtonKind.Ghost);
                matBtn.Margin = new Thickness(0, 0, 6, 0);
                matBtn.Tag = region;
                matBtn.Click += EditRegionMaterial_Click;
                actions.Children.Add(matBtn);
            }

            Button reset = CreateCompactButton("重置位置", ButtonKind.Ghost);
            reset.Margin = new Thickness(0, 0, 6, 0);
            reset.Tag = region.Id;
            reset.Click += ResetRegion_Click;
            actions.Children.Add(reset);

            Button remove = CreateCompactButton("解除分区", ButtonKind.Danger);
            remove.Tag = region.Id;
            remove.Click += RemoveRegion_Click;
            actions.Children.Add(remove);

            Grid.SetColumn(actions, 2);
            row.Children.Add(actions);
            card.Child = row;
            return card;
        }

        private static string DescribeRegionDock(RegionConfig region)
        {
            if (region == null)
            {
                return "未贴边";
            }

            if (string.Equals(region.DockAnchor, RegionConfig.DockAnchorFree, StringComparison.OrdinalIgnoreCase))
            {
                return "不贴边";
            }

            string edge = region.DockEdge ?? "";
            if (string.Equals(edge, RegionConfig.DockTop, StringComparison.OrdinalIgnoreCase))
            {
                return "贴靠顶部";
            }
            if (string.Equals(edge, RegionConfig.DockBottom, StringComparison.OrdinalIgnoreCase))
            {
                return "贴靠底部";
            }
            if (string.Equals(edge, RegionConfig.DockLeft, StringComparison.OrdinalIgnoreCase))
            {
                return "贴靠左侧";
            }
            if (string.Equals(edge, RegionConfig.DockRight, StringComparison.OrdinalIgnoreCase))
            {
                return "贴靠右侧";
            }

            return "未贴边";
        }

        private static bool HasCustomRegionMaterial(RegionConfig region)
        {
            if (region == null)
            {
                return false;
            }

            return !string.IsNullOrWhiteSpace(region.MaterialPreset) ||
                region.MaterialOpacity.HasValue ||
                region.MaterialTint.HasValue ||
                region.MaterialBorder.HasValue ||
                region.MaterialShadow.HasValue;
        }

        private void EditRegionMaterial_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            RegionConfig region = button == null ? null : button.Tag as RegionConfig;
            if (region == null)
            {
                return;
            }

            MaterialWindow editor = new MaterialWindow(
                region,
                _config,
                delegate
                {
                    ConfigStore.Save(_config);
                    if (_desktop != null)
                    {
                        _desktop.ApplyMaterialSettings();
                    }
                    RefreshRegionList();
                });
            editor.Owner = this;
            editor.ShowDialog();
        }

        private UIElement CreateRegionGlyph()
        {
            Border glyph = new Border();
            glyph.Width = 44;
            glyph.Height = 44;
            glyph.CornerRadius = new CornerRadius(11);
            glyph.Background = GlassTheme.CreateBrush(36, 112, 208, 255);
            glyph.BorderBrush = GlassTheme.CreateBrush(54, 139, 226, 255);
            glyph.BorderThickness = new Thickness(1);
            glyph.VerticalAlignment = VerticalAlignment.Center;

            Grid inner = new Grid();
            inner.Width = 24;
            inner.Height = 20;
            inner.HorizontalAlignment = HorizontalAlignment.Center;
            inner.VerticalAlignment = VerticalAlignment.Center;

            Border top = new Border();
            top.Width = 24;
            top.Height = 6;
            top.HorizontalAlignment = HorizontalAlignment.Left;
            top.VerticalAlignment = VerticalAlignment.Top;
            top.Background = GlassTheme.CreateBrush(242, 255, 255, 255);
            top.CornerRadius = new CornerRadius(2);
            inner.Children.Add(top);

            Border left = new Border();
            left.Width = 11;
            left.Height = 10;
            left.HorizontalAlignment = HorizontalAlignment.Left;
            left.VerticalAlignment = VerticalAlignment.Bottom;
            left.Background = GlassTheme.CreateBrush(178, 224, 241, 255);
            left.CornerRadius = new CornerRadius(2);
            inner.Children.Add(left);

            Border right = new Border();
            right.Width = 10;
            right.Height = 10;
            right.HorizontalAlignment = HorizontalAlignment.Right;
            right.VerticalAlignment = VerticalAlignment.Bottom;
            right.Background = GlassTheme.CreateBrush(142, 198, 236, 255);
            right.CornerRadius = new CornerRadius(2);
            inner.Children.Add(right);

            glyph.Child = inner;
            return glyph;
        }

        // =====================================================================
        // 2. 外观材质页 (appearance)
        // =====================================================================

        private UIElement BuildAppearancePage()
        {
            StackPanel page = new StackPanel();
            _materialPresetCards.Clear();
            _materialPresetBadges.Clear();

            if (MaterialUiEnabled)
            {
                Border matCard = CreateSectionCard(new Thickness(0), new Thickness(18, 16, 18, 18));
                StackPanel matStack = new StackPanel();

                Grid matHeader = new Grid();
                matHeader.Margin = new Thickness(0, 0, 0, 14);
                matHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                matHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                StackPanel matTitleStack = new StackPanel();
                TextBlock matTitle = GlassTheme.CreateText("全局玻璃材质", 14.5, false);
                matTitle.FontWeight = FontWeights.SemiBold;
                matTitleStack.Children.Add(matTitle);

                TextBlock matSub = GlassTheme.CreateText(
                    "调整所有未单独覆盖材质的分区的通透感、底色冷暖深浅、高光描边与投影强度",
                    11.5,
                    true);
                matSub.Margin = new Thickness(0, 3, 0, 0);
                matSub.TextWrapping = TextWrapping.Wrap;
                matTitleStack.Children.Add(matSub);
                Grid.SetColumn(matTitleStack, 0);
                matHeader.Children.Add(matTitleStack);

                Button resetMat = CreateCompactButton("恢复默认质感", ButtonKind.Ghost);
                resetMat.Click += ResetGlobalMaterial_Click;
                Grid.SetColumn(resetMat, 1);
                matHeader.Children.Add(resetMat);
                matStack.Children.Add(matHeader);

                // 实时玻璃材质壁纸预览条
                matStack.Children.Add(BuildMaterialLivePreview());

                // 三种预设选择卡
                UniformGrid presetGrid = new UniformGrid();
                presetGrid.Columns = 3;
                presetGrid.Margin = new Thickness(0, 12, 0, 14);
                presetGrid.Children.Add(CreateMaterialPresetCard(
                    "高透玻璃",
                    "清透轻盈，最大化展现桌面壁纸光影",
                    AppConfig.MaterialGlass,
                    new Thickness(0, 0, 8, 0)));
                presetGrid.Children.Add(CreateMaterialPresetCard(
                    "磨砂玻璃",
                    "柔和雾面高光，复杂壁纸下图标更清晰",
                    AppConfig.MaterialFrosted,
                    new Thickness(4, 0, 4, 0)));
                presetGrid.Children.Add(CreateMaterialPresetCard(
                    "纯色暗块",
                    "沉稳低透底色，适合极高对比亮色壁纸",
                    AppConfig.MaterialSolid,
                    new Thickness(8, 0, 0, 0)));
                matStack.Children.Add(presetGrid);

                // 4 项精细滑块 (2x2)
                Grid materialGrid = CreateTwoColumnParameterGrid();

                int matOpacity = _config.MaterialOpacity ?? AppConfig.DefaultMaterialOpacity;
                _matOpacityBox = CreateNumberBox(matOpacity, 0, 100, 4, Material_Changed);
                _matOpacitySlider = CreateMaterialSlider(matOpacity, _matOpacityBox);
                AddParameterCell(
                    materialGrid, 0, 0,
                    "背景不透明度",
                    "数值越高底色越厚实（最低保留 5% 防穿透）",
                    _matOpacitySlider, _matOpacityBox, "%");

                int matTint = _config.MaterialTint ?? AppConfig.DefaultMaterialTint;
                _matTintBox = CreateNumberBox(matTint, 0, 100, 4, Material_Changed);
                _matTintSlider = CreateMaterialSlider(matTint, _matTintBox);
                AddParameterCell(
                    materialGrid, 0, 2,
                    "底色深浅",
                    "越小越明亮通透，越大越偏深邃暗调",
                    _matTintSlider, _matTintBox, "%");

                int matBorder = _config.MaterialBorder ?? AppConfig.DefaultMaterialBorder;
                _matBorderBox = CreateNumberBox(matBorder, 0, 100, 4, Material_Changed);
                _matBorderSlider = CreateMaterialSlider(matBorder, _matBorderBox);
                AddParameterCell(
                    materialGrid, 1, 0,
                    "描边强度",
                    "控制分区四周玻璃切边高光的锐利程度",
                    _matBorderSlider, _matBorderBox, "%");

                int matShadow = _config.MaterialShadow ?? AppConfig.DefaultMaterialShadow;
                _matShadowBox = CreateNumberBox(matShadow, 0, 100, 4, Material_Changed);
                _matShadowSlider = CreateMaterialSlider(matShadow, _matShadowBox);
                AddParameterCell(
                    materialGrid, 1, 2,
                    "阴影强度",
                    "控制分区悬浮在桌面壁纸上方的投影浓度",
                    _matShadowSlider, _matShadowBox, "%");

                matStack.Children.Add(materialGrid);
                matCard.Child = matStack;
                page.Children.Add(matCard);

                UpdateMaterialPresetSelectionVisuals();
                UpdateMaterialLivePreview();
            }

            return page;
        }

        // =====================================================================
        // 3. 贴边与磁吸页 (dock)
        // =====================================================================

        private UIElement BuildDockPage()
        {
            StackPanel page = new StackPanel();

            // 卡片 1：拖动磁吸与对齐辅助线
            Border snapCard = CreateSectionCard(new Thickness(0, 0, 0, 14), new Thickness(18, 16, 18, 16));
            StackPanel snapStack = new StackPanel();

            TextBlock snapTitle = GlassTheme.CreateText("拖动磁吸与对齐辅助线", 14.5, false);
            snapTitle.FontWeight = FontWeights.SemiBold;
            snapStack.Children.Add(snapTitle);

            TextBlock snapSub = GlassTheme.CreateText(
                "拖动或调整分区尺寸时的吸附对齐体验（拖动时按住 Ctrl 可成组联动相邻分区，按住 Alt 可临时跳过贴边）",
                11.5,
                true);
            snapSub.Margin = new Thickness(0, 3, 0, 12);
            snapSub.TextWrapping = TextWrapping.Wrap;
            snapStack.Children.Add(snapSub);

            _enableSnapCheck = CreateSwitch(_config.EnableSnap == true, EnableSnap_Changed);
            snapStack.Children.Add(CreateSettingToggleRow(
                "分区边缘磁吸对齐",
                "拖动分区靠近相邻分区时自动吸附对齐并留出整齐间距（按住 Ctrl 拖动可成组联动相邻分区）",
                _enableSnapCheck));

            snapStack.Children.Add(CreateRowDivider());

            _enableGuidesCheck = CreateSwitch(_config.EnableGuides != false, EnableGuides_Changed);
            snapStack.Children.Add(CreateSettingToggleRow(
                "显示对齐参考线",
                "拖动或调整分区尺寸时，实时绘制与其他分区的边缘对齐辅助线",
                _enableGuidesCheck));

            snapCard.Child = snapStack;
            page.Children.Add(snapCard);

            // 卡片 2：边缘贴靠与安全边距
            Border dockCard = CreateSectionCard(new Thickness(0), new Thickness(18, 16, 18, 18));
            StackPanel dockStack = new StackPanel();

            Grid dockHeader = new Grid();
            dockHeader.Margin = new Thickness(0, 0, 0, 14);
            dockHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dockHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel dockTitleStack = new StackPanel();
            TextBlock dockTitle = GlassTheme.CreateText("边缘贴靠与安全边距", 14.5, false);
            dockTitle.FontWeight = FontWeights.SemiBold;
            dockTitleStack.Children.Add(dockTitle);

            TextBlock dockSub = GlassTheme.CreateText(
                "调节屏幕四边自动贴靠的触发灵敏度，以及为桌面挂件或任务栏预留的安全留白",
                11.5,
                true);
            dockSub.Margin = new Thickness(0, 3, 0, 0);
            dockSub.TextWrapping = TextWrapping.Wrap;
            dockTitleStack.Children.Add(dockSub);
            Grid.SetColumn(dockTitleStack, 0);
            dockHeader.Children.Add(dockTitleStack);

            Button resetDock = CreateCompactButton("恢复默认", ButtonKind.Ghost);
            resetDock.Click += ResetDockSettings_Click;
            Grid.SetColumn(resetDock, 1);
            dockHeader.Children.Add(resetDock);
            dockStack.Children.Add(dockHeader);

            Grid dockGrid = CreateTwoColumnParameterGrid();
            dockGrid.Margin = new Thickness(0, 2, 0, 0);

            _edgeDockBandBox = CreateNumberBox(
                _config.GetEdgeDockBand(), 0, 240, 1, EdgeDockBand_Changed);
            _edgeDockBandSlider = CreateDockSlider(
                _config.GetEdgeDockBand(), 0, 240, 1, _edgeDockBandBox);
            AddParameterCell(
                dockGrid, 0, 0,
                "贴边触发灵敏度",
                "靠近屏幕四边多少像素内自动吸附贴边",
                _edgeDockBandSlider, _edgeDockBandBox, "px");

            _safeTopBox = CreateNumberBox(
                _config.GetSafeInset(RegionConfig.DockTop), 0, 400, 4, SafeInset_Changed);
            _safeTopSlider = CreateDockSlider(
                _config.GetSafeInset(RegionConfig.DockTop), 0, 400, 4, _safeTopBox);
            AddParameterCell(
                dockGrid, 0, 2,
                "顶部安全边距",
                "让开顶部状态栏或 Rainmeter 时钟挂件",
                _safeTopSlider, _safeTopBox, "px");

            _safeBottomBox = CreateNumberBox(
                _config.GetSafeInset(RegionConfig.DockBottom), 0, 400, 4, SafeInset_Changed);
            _safeBottomSlider = CreateDockSlider(
                _config.GetSafeInset(RegionConfig.DockBottom), 0, 400, 4, _safeBottomBox);
            AddParameterCell(
                dockGrid, 1, 0,
                "底部安全边距",
                "在工作区底部额外留白，避免紧贴任务栏",
                _safeBottomSlider, _safeBottomBox, "px");

            double sideInset = Math.Max(
                _config.GetSafeInset(RegionConfig.DockLeft),
                _config.GetSafeInset(RegionConfig.DockRight));
            _safeSideBox = CreateNumberBox(sideInset, 0, 400, 4, SafeInset_Changed);
            _safeSideSlider = CreateDockSlider(sideInset, 0, 400, 4, _safeSideBox);
            AddParameterCell(
                dockGrid, 1, 2,
                "左右安全边距",
                "在屏幕左右两侧对称预留安全呼吸间距",
                _safeSideSlider, _safeSideBox, "px");

            dockStack.Children.Add(dockGrid);
            dockCard.Child = dockStack;
            page.Children.Add(dockCard);

            return page;
        }

        private UIElement BuildMaterialLivePreview()
        {
            Border stage = new Border();
            stage.Height = 132;
            stage.CornerRadius = new CornerRadius(11);
            stage.ClipToBounds = true;
            stage.BorderBrush = GlassTheme.CreateBrush(34, 255, 255, 255);
            stage.BorderThickness = new Thickness(1);

            LinearGradientBrush wallpaper = new LinearGradientBrush();
            wallpaper.StartPoint = new Point(0, 0);
            wallpaper.EndPoint = new Point(1, 1);
            wallpaper.GradientStops.Add(new GradientStop(Color.FromRgb(18, 36, 68), 0.0));
            wallpaper.GradientStops.Add(new GradientStop(Color.FromRgb(32, 68, 112), 0.48));
            wallpaper.GradientStops.Add(new GradientStop(Color.FromRgb(64, 46, 98), 1.0));
            stage.Background = wallpaper;

            Grid canvasGrid = new Grid();

            // 模拟壁纸色彩光斑，方便直观看出透明度与磨砂对比
            Border orbLeft = new Border();
            orbLeft.Width = 140;
            orbLeft.Height = 140;
            orbLeft.CornerRadius = new CornerRadius(70);
            orbLeft.HorizontalAlignment = HorizontalAlignment.Left;
            orbLeft.VerticalAlignment = VerticalAlignment.Top;
            orbLeft.Margin = new Thickness(42, -36, 0, 0);
            orbLeft.Background = GlassTheme.CreateBrush(92, 82, 206, 255);
            canvasGrid.Children.Add(orbLeft);

            Border orbRight = new Border();
            orbRight.Width = 120;
            orbRight.Height = 120;
            orbRight.CornerRadius = new CornerRadius(60);
            orbRight.HorizontalAlignment = HorizontalAlignment.Right;
            orbRight.VerticalAlignment = VerticalAlignment.Bottom;
            orbRight.Margin = new Thickness(0, 0, 68, -42);
            orbRight.Background = GlassTheme.CreateBrush(88, 255, 146, 198);
            canvasGrid.Children.Add(orbRight);

            Border tagPill = new Border();
            tagPill.HorizontalAlignment = HorizontalAlignment.Left;
            tagPill.VerticalAlignment = VerticalAlignment.Top;
            tagPill.Margin = new Thickness(10, 8, 0, 0);
            tagPill.Padding = new Thickness(8, 2, 8, 2);
            tagPill.CornerRadius = new CornerRadius(6);
            tagPill.Background = GlassTheme.CreateBrush(136, 9, 15, 26);
            tagPill.BorderBrush = GlassTheme.CreateBrush(42, 255, 255, 255);
            tagPill.BorderThickness = new Thickness(1);

            _matPreviewTag = GlassTheme.CreateText("实时材质预览", 10.5, true);
            _matPreviewTag.Foreground = GlassTheme.TextPrimaryBrush;
            tagPill.Child = _matPreviewTag;
            canvasGrid.Children.Add(tagPill);

            _matPreviewRegion = new Border();
            _matPreviewRegion.Width = 310;
            _matPreviewRegion.Height = 80;
            _matPreviewRegion.Margin = new Thickness(0, 18, 0, 0);
            _matPreviewRegion.CornerRadius = new CornerRadius(13);
            _matPreviewRegion.BorderThickness = new Thickness(1);
            _matPreviewRegion.Padding = new Thickness(8, 6, 8, 6);
            _matPreviewRegion.HorizontalAlignment = HorizontalAlignment.Center;
            _matPreviewRegion.VerticalAlignment = VerticalAlignment.Center;

            Grid mockRegionGrid = new Grid();
            mockRegionGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
            mockRegionGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border mockHeader = new Border();
            mockHeader.CornerRadius = new CornerRadius(5);
            mockHeader.Background = GlassTheme.CreateBrush(26, 255, 255, 255);
            mockHeader.Padding = new Thickness(8, 0, 8, 0);

            Grid mockHeaderRow = new Grid();
            TextBlock mockTitle = GlassTheme.CreateText("常用工作台 · 玻璃预览", 11, false);
            mockTitle.FontWeight = FontWeights.SemiBold;
            mockTitle.VerticalAlignment = VerticalAlignment.Center;
            mockHeaderRow.Children.Add(mockTitle);

            TextBlock mockArrow = GlassTheme.CreateText("▾", 11, true);
            mockArrow.HorizontalAlignment = HorizontalAlignment.Right;
            mockArrow.VerticalAlignment = VerticalAlignment.Center;
            mockHeaderRow.Children.Add(mockArrow);
            mockHeader.Child = mockHeaderRow;
            Grid.SetRow(mockHeader, 0);
            mockRegionGrid.Children.Add(mockHeader);

            StackPanel mockIcons = new StackPanel();
            mockIcons.Orientation = Orientation.Horizontal;
            mockIcons.Margin = new Thickness(4, 7, 0, 0);
            mockIcons.Children.Add(CreateMockAppChip(Color.FromRgb(92, 192, 255), "终端"));
            mockIcons.Children.Add(CreateMockAppChip(Color.FromRgb(118, 224, 166), "文档"));
            mockIcons.Children.Add(CreateMockAppChip(Color.FromRgb(255, 186, 108), "设计稿"));
            mockIcons.Children.Add(CreateMockAppChip(Color.FromRgb(196, 152, 255), "脚本"));
            Grid.SetRow(mockIcons, 1);
            mockRegionGrid.Children.Add(mockIcons);

            _matPreviewRegion.Child = mockRegionGrid;
            canvasGrid.Children.Add(_matPreviewRegion);

            stage.Child = canvasGrid;
            return stage;
        }

        private static UIElement CreateMockAppChip(Color color, string name)
        {
            StackPanel chip = new StackPanel();
            chip.Orientation = Orientation.Horizontal;
            chip.VerticalAlignment = VerticalAlignment.Center;
            chip.Margin = new Thickness(0, 0, 14, 0);

            Border dot = new Border();
            dot.Width = 18;
            dot.Height = 18;
            dot.CornerRadius = new CornerRadius(5);
            dot.Background = new SolidColorBrush(Color.FromArgb(220, color.R, color.G, color.B));
            dot.Margin = new Thickness(0, 0, 5, 0);
            chip.Children.Add(dot);

            TextBlock label = GlassTheme.CreateText(name, 11, false);
            label.VerticalAlignment = VerticalAlignment.Center;
            chip.Children.Add(label);
            return chip;
        }

        private UIElement CreateMaterialPresetCard(string title, string desc, string preset, Thickness margin)
        {
            Border card = new Border();
            card.Margin = margin;
            card.Padding = new Thickness(13, 11, 13, 11);
            card.CornerRadius = new CornerRadius(10);
            card.Background = CardInsetBrush;
            card.BorderBrush = SettingsBorderBrush;
            card.BorderThickness = new Thickness(1);
            card.Cursor = Cursors.Hand;
            card.Tag = preset;

            StackPanel stack = new StackPanel();
            Grid topRow = new Grid();
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock heading = GlassTheme.CreateText(title, 13, false);
            heading.FontWeight = FontWeights.SemiBold;
            heading.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(heading, 0);
            topRow.Children.Add(heading);

            TextBlock activeTag = GlassTheme.CreateText("当前", 10.5, false);
            activeTag.Foreground = AccentBrush;
            activeTag.FontWeight = FontWeights.SemiBold;
            activeTag.VerticalAlignment = VerticalAlignment.Center;
            activeTag.Visibility = Visibility.Collapsed;
            Grid.SetColumn(activeTag, 1);
            topRow.Children.Add(activeTag);

            stack.Children.Add(topRow);

            TextBlock sub = GlassTheme.CreateText(desc, 11, true);
            sub.Margin = new Thickness(0, 4, 0, 0);
            sub.TextWrapping = TextWrapping.Wrap;
            stack.Children.Add(sub);

            card.Child = stack;
            card.MouseLeftButtonDown += delegate
            {
                ApplyMaterialPreset(preset);
            };

            _materialPresetCards[preset] = card;
            _materialPresetBadges[preset] = activeTag;
            return card;
        }

        private void ApplyMaterialPreset(string preset)
        {
            string normalized = ConfigStore.NormalizeMaterialPreset(preset);
            if (string.IsNullOrEmpty(normalized))
            {
                normalized = AppConfig.MaterialGlass;
            }

            _config.MaterialPreset = normalized;
            UpdateMaterialPresetSelectionVisuals();
            UpdateMaterialLivePreview();
            ConfigStore.Save(_config);
            if (_desktop != null)
            {
                _desktop.ApplyMaterialSettings();
            }
        }

        private void ResetGlobalMaterial_Click(object sender, RoutedEventArgs e)
        {
            _config.MaterialPreset = AppConfig.MaterialGlass;
            _config.MaterialOpacity = AppConfig.DefaultMaterialOpacity;
            _config.MaterialTint = AppConfig.DefaultMaterialTint;
            _config.MaterialBorder = AppConfig.DefaultMaterialBorder;
            _config.MaterialShadow = AppConfig.DefaultMaterialShadow;

            _matSyncBusy = true;
            try
            {
                if (_matOpacitySlider != null) _matOpacitySlider.Value = AppConfig.DefaultMaterialOpacity;
                if (_matOpacityBox != null) _matOpacityBox.Text = AppConfig.DefaultMaterialOpacity.ToString();
                if (_matTintSlider != null) _matTintSlider.Value = AppConfig.DefaultMaterialTint;
                if (_matTintBox != null) _matTintBox.Text = AppConfig.DefaultMaterialTint.ToString();
                if (_matBorderSlider != null) _matBorderSlider.Value = AppConfig.DefaultMaterialBorder;
                if (_matBorderBox != null) _matBorderBox.Text = AppConfig.DefaultMaterialBorder.ToString();
                if (_matShadowSlider != null) _matShadowSlider.Value = AppConfig.DefaultMaterialShadow;
                if (_matShadowBox != null) _matShadowBox.Text = AppConfig.DefaultMaterialShadow.ToString();
            }
            finally
            {
                _matSyncBusy = false;
            }

            UpdateMaterialPresetSelectionVisuals();
            UpdateMaterialLivePreview();
            ConfigStore.Save(_config);
            if (_desktop != null)
            {
                _desktop.ApplyMaterialSettings();
            }
        }

        private void UpdateMaterialPresetSelectionVisuals()
        {
            string current = ConfigStore.NormalizeMaterialPreset(_config.MaterialPreset);
            if (string.IsNullOrEmpty(current))
            {
                current = AppConfig.MaterialGlass;
            }

            foreach (KeyValuePair<string, Border> pair in _materialPresetCards)
            {
                bool selected = string.Equals(pair.Key, current, StringComparison.Ordinal);
                pair.Value.Background = selected ? AccentSoftBrush : CardInsetBrush;
                pair.Value.BorderBrush = selected ? AccentBorderBrush : SettingsBorderBrush;

                TextBlock badge;
                if (_materialPresetBadges.TryGetValue(pair.Key, out badge))
                {
                    badge.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }

        private void UpdateMaterialLivePreview()
        {
            if (_matPreviewRegion == null)
            {
                return;
            }

            string preset = ConfigStore.NormalizeMaterialPreset(_config.MaterialPreset);
            if (string.IsNullOrEmpty(preset))
            {
                preset = AppConfig.MaterialGlass;
            }

            int opacity = Math.Max(0, Math.Min(100, _config.MaterialOpacity ?? AppConfig.DefaultMaterialOpacity));
            int tint = Math.Max(0, Math.Min(100, _config.MaterialTint ?? AppConfig.DefaultMaterialTint));
            int border = Math.Max(0, Math.Min(100, _config.MaterialBorder ?? AppConfig.DefaultMaterialBorder));
            int shadow = Math.Max(0, Math.Min(100, _config.MaterialShadow ?? AppConfig.DefaultMaterialShadow));

            _matPreviewRegion.Background = BuildPreviewMaterialBackground(preset, Math.Max(5, opacity), tint);
            _matPreviewRegion.BorderBrush = BuildPreviewMaterialBorder(preset, border);
            _matPreviewRegion.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 22,
                ShadowDepth = 4,
                Opacity = Math.Max(0.0, Math.Min(0.85, shadow / 100.0 * 0.85))
            };

            if (_matPreviewTag != null)
            {
                string presetName = string.Equals(preset, AppConfig.MaterialFrosted, StringComparison.Ordinal)
                    ? "磨砂玻璃"
                    : (string.Equals(preset, AppConfig.MaterialSolid, StringComparison.Ordinal) ? "纯色暗块" : "高透玻璃");
                _matPreviewTag.Text = "实时预览 · " + presetName + " · 不透明度 " + opacity.ToString() + "%";
            }
        }

        private static byte ClampPreviewByte(double value)
        {
            if (value <= 0.0) return 0;
            if (value >= 255.0) return 255;
            return (byte)Math.Round(value);
        }

        private static Brush BuildPreviewMaterialBackground(string preset, int opacity, int tint)
        {
            double dark = 1.0 + ((30.0 - tint) / 100.0 * 0.8);
            if (string.Equals(preset, AppConfig.MaterialSolid, StringComparison.Ordinal))
            {
                double level = 70.0 * dark;
                byte alpha = ClampPreviewByte(Math.Max(1.0, 150.0 + (opacity / 100.0 * 105.0)));
                return new SolidColorBrush(Color.FromArgb(
                    alpha,
                    ClampPreviewByte(level),
                    ClampPreviewByte(level + 4.0),
                    ClampPreviewByte(level + 12.0)));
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
                Color.FromArgb(ClampPreviewByte(Math.Max(1.0, highlight * scale)), 255, 255, 255), 0.0));
            brush.GradientStops.Add(new GradientStop(
                Color.FromArgb(
                    ClampPreviewByte(Math.Max(1.0, middle * scale)),
                    ClampPreviewByte(24 * dark),
                    ClampPreviewByte(32 * dark),
                    ClampPreviewByte(48 * dark)), 0.48));
            brush.GradientStops.Add(new GradientStop(
                Color.FromArgb(
                    ClampPreviewByte(Math.Max(1.0, bottom * scale)),
                    ClampPreviewByte(112 * dark),
                    ClampPreviewByte(160 * dark),
                    ClampPreviewByte(222 * dark)), 1.0));
            return brush;
        }

        private static Brush BuildPreviewMaterialBorder(string preset, int border)
        {
            if (string.Equals(preset, AppConfig.MaterialSolid, StringComparison.Ordinal))
            {
                return new SolidColorBrush(Color.FromArgb(ClampPreviewByte(border / 100.0 * 255.0), 255, 255, 255));
            }

            double scale = border / (double)AppConfig.DefaultMaterialBorder;
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new Point(0, 0);
            brush.EndPoint = new Point(1, 1);
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(ClampPreviewByte(190 * scale), 255, 255, 255), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(ClampPreviewByte(72 * scale), 255, 255, 255), 0.5));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(ClampPreviewByte(150 * scale), 190, 226, 255), 1.0));
            return brush;
        }

        // =====================================================================
        // 3. 隐身与交互页 (settings)
        // =====================================================================

        private UIElement BuildSettingsPage()
        {
            StackPanel page = new StackPanel();

            // 卡片 1：自动隐身节奏（双列紧凑）
            Border timingCard = CreateSectionCard(new Thickness(0, 0, 0, 14), new Thickness(18, 16, 18, 18));
            StackPanel timingStack = new StackPanel();

            TextBlock timingTitle = GlassTheme.CreateText("自动隐身节奏", 14.5, false);
            timingTitle.FontWeight = FontWeights.SemiBold;
            timingStack.Children.Add(timingTitle);

            TextBlock timingSub = GlassTheme.CreateText(
                "平时让桌面露出干净壁纸，仅在鼠标靠近分区时柔和显现；以下调节实时生效",
                11.5,
                true);
            timingSub.Margin = new Thickness(0, 3, 0, 14);
            timingSub.TextWrapping = TextWrapping.Wrap;
            timingStack.Children.Add(timingSub);

            _hideDelaySlider = CreateSlider(0, 20, Math.Max(0, _config.IdleSeconds), 0.5, 1, 0.5);
            _hideDelayValue = CreateValuePillText(_hideDelaySlider.Value.ToString("0.#") + " 秒");
            _hideDelaySlider.ValueChanged += HideDelay_Changed;

            _fadeSlider = CreateSlider(0.1, 3, Math.Max(0.1, _config.FadeSeconds), 0.1, 0.2, 0.1);
            _fadeValue = CreateValuePillText(_fadeSlider.Value.ToString("0.#") + " 秒");
            _fadeSlider.ValueChanged += Fade_Changed;

            UniformGrid timingGrid = new UniformGrid();
            timingGrid.Columns = 2;
            timingGrid.Children.Add(CreateCompactSliderCard(
                "鼠标移出后隐藏延迟",
                "光标离开分区边界后等待多久开始隐身（0 秒为立即淡出）",
                _hideDelaySlider,
                _hideDelayValue,
                new Thickness(0, 0, 7, 0)));
            timingGrid.Children.Add(CreateCompactSliderCard(
                "隐身渐隐动画时长",
                "分区显现与隐身时透明度过渡动画的持续秒数",
                _fadeSlider,
                _fadeValue,
                new Thickness(7, 0, 0, 0)));
            timingStack.Children.Add(timingGrid);

            timingCard.Child = timingStack;
            page.Children.Add(timingCard);

            // 卡片 2：图标分组与拖拽手势（双列紧凑 + 恢复默认）
            Border gestureCard = CreateSectionCard(new Thickness(0, 0, 0, 14), new Thickness(18, 16, 18, 18));
            StackPanel gestureStack = new StackPanel();

            Grid gestureHeader = new Grid();
            gestureHeader.Margin = new Thickness(0, 0, 0, 14);
            gestureHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            gestureHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel gestureTitleStack = new StackPanel();
            gestureTitleStack.Margin = new Thickness(0, 0, 12, 0);
            TextBlock gestureTitle = GlassTheme.CreateText("图标分组与拖拽手势", 14.5, false);
            gestureTitle.FontWeight = FontWeights.SemiBold;
            gestureTitleStack.Children.Add(gestureTitle);

            TextBlock gestureSub = GlassTheme.CreateText(
                "调节分区内分组方格自动展开与拖动停留固定网格的触发时长，以下调节即时生效",
                11.5,
                true);
            gestureSub.Margin = new Thickness(0, 3, 0, 0);
            gestureSub.TextWrapping = TextWrapping.Wrap;
            gestureTitleStack.Children.Add(gestureSub);
            Grid.SetColumn(gestureTitleStack, 0);
            gestureHeader.Children.Add(gestureTitleStack);

            Button resetGestureBtn = CreateCompactButton("恢复默认", ButtonKind.Ghost);
            resetGestureBtn.VerticalAlignment = VerticalAlignment.Center;
            resetGestureBtn.Click += delegate
            {
                if (_groupHoverDelaySlider != null)
                {
                    _groupHoverDelaySlider.Value = AppConfig.DefaultGroupHoverOpenDelayMs;
                }
                if (_pinHoldDelaySlider != null)
                {
                    _pinHoldDelaySlider.Value = AppConfig.DefaultCustomPinHoldDelayMs;
                }
            };
            Grid.SetColumn(resetGestureBtn, 1);
            gestureHeader.Children.Add(resetGestureBtn);
            gestureStack.Children.Add(gestureHeader);

            int groupHoverDelay = _config.GroupHoverOpenDelayMs ?? AppConfig.DefaultGroupHoverOpenDelayMs;
            _groupHoverDelaySlider = CreateSlider(0, 1500, groupHoverDelay, 20, 100, 20);
            _groupHoverDelayValue = CreateValuePillText(FormatGroupHoverDelay(groupHoverDelay));
            _groupHoverDelaySlider.ValueChanged += GroupHoverDelay_Changed;

            int pinHoldDelay = _config.CustomPinHoldDelayMs ?? AppConfig.DefaultCustomPinHoldDelayMs;
            _pinHoldDelaySlider = CreateSlider(100, 2000, pinHoldDelay, 50, 150, 50);
            _pinHoldDelayValue = CreateValuePillText(FormatPinHoldDelay(pinHoldDelay));
            _pinHoldDelaySlider.ValueChanged += PinHoldDelay_Changed;

            UniformGrid gestureGrid = new UniformGrid();
            gestureGrid.Columns = 2;
            gestureGrid.Children.Add(CreateCompactSliderCard(
                "分组悬停展开延迟",
                "鼠标悬停在分组方格上多久后自动展开（调大更便于直接拖动分组）",
                _groupHoverDelaySlider,
                _groupHoverDelayValue,
                new Thickness(0, 0, 7, 0)));
            gestureGrid.Children.Add(CreateCompactSliderCard(
                "拖动停留固定延迟",
                "自动排序模式下拖到空白网格停住多久后固定位置（越小越快固定）",
                _pinHoldDelaySlider,
                _pinHoldDelayValue,
                new Thickness(7, 0, 0, 0)));
            gestureStack.Children.Add(gestureGrid);

            gestureCard.Child = gestureStack;
            page.Children.Add(gestureCard);

            // 收起后临时展开触发范围卡片
            Border hoverCard = CreateSectionCard(new Thickness(0, 0, 0, 14), new Thickness(18, 16, 18, 18));
            StackPanel hoverStack = new StackPanel();

            TextBlock hoverTitle = GlassTheme.CreateText("窄条收起后的悬停展开方式", 14.5, false);
            hoverTitle.FontWeight = FontWeights.SemiBold;
            hoverStack.Children.Add(hoverTitle);

            TextBlock hoverSub = GlassTheme.CreateText(
                "当分区点击收起为窄条后，选择鼠标靠近时触发临时展开的热区范围",
                11.5,
                true);
            hoverSub.Margin = new Thickness(0, 3, 0, 14);
            hoverSub.TextWrapping = TextWrapping.Wrap;
            hoverStack.Children.Add(hoverSub);

            bool collapseHoverRow = string.Equals(
                _config.CollapseHoverTrigger,
                AppConfig.CollapseHoverRow,
                StringComparison.OrdinalIgnoreCase);

            _collapseHoverButtonRadio = CreateRadioButton("仅悬停折叠按钮");
            _collapseHoverButtonRadio.GroupName = "GhostDeskCollapseHover";
            _collapseHoverButtonRadio.IsChecked = !collapseHoverRow;
            _collapseHoverButtonRadio.FontWeight = FontWeights.SemiBold;

            _collapseHoverRowRadio = CreateRadioButton("悬停整个标题栏");
            _collapseHoverRowRadio.GroupName = "GhostDeskCollapseHover";
            _collapseHoverRowRadio.IsChecked = collapseHoverRow;
            _collapseHoverRowRadio.FontWeight = FontWeights.SemiBold;

            _collapseHoverButtonRadio.Checked += CollapseHover_Changed;
            _collapseHoverRowRadio.Checked += CollapseHover_Changed;

            UniformGrid choiceGrid = new UniformGrid();
            choiceGrid.Columns = 2;

            _collapseButtonCard = CreateRadioOptionCard(
                _collapseHoverButtonRadio,
                "只有光标精确移到标题栏角落的收起/展开小箭头上才临时展开，大幅减少鼠标划过屏幕边缘时的误触。",
                new Thickness(0, 0, 7, 0));
            choiceGrid.Children.Add(_collapseButtonCard);

            _collapseRowCard = CreateRadioOptionCard(
                _collapseHoverRowRadio,
                "光标移入收起窄条的任意标题区域即刻自动展开，适合频繁取用贴边分区的图标。",
                new Thickness(7, 0, 0, 0));
            choiceGrid.Children.Add(_collapseRowCard);

            hoverStack.Children.Add(choiceGrid);
            hoverCard.Child = hoverStack;
            page.Children.Add(hoverCard);

            UpdateCollapseOptionCardVisuals();

            // 交互快捷提示条
            page.Children.Add(CreateTipBanner(
                "快捷控制提示：双击右下角系统托盘中的 GhostDesk 图标，可随时一键切换「暂停自动隐藏（常驻显示）」与「自动隐身」模式。"));

            return page;
        }

        private Border CreateRadioOptionCard(RadioButton radio, string description, Thickness margin)
        {
            Border card = new Border();
            card.Margin = margin;
            card.Padding = new Thickness(14, 12, 14, 12);
            card.CornerRadius = new CornerRadius(10);
            card.Background = CardInsetBrush;
            card.BorderBrush = SettingsBorderBrush;
            card.BorderThickness = new Thickness(1);
            card.Cursor = Cursors.Hand;

            StackPanel stack = new StackPanel();
            stack.Children.Add(radio);

            TextBlock desc = GlassTheme.CreateText(description, 11.5, true);
            desc.Margin = new Thickness(26, 5, 0, 0);
            desc.TextWrapping = TextWrapping.Wrap;
            stack.Children.Add(desc);

            card.Child = stack;
            card.MouseLeftButtonDown += delegate
            {
                radio.IsChecked = true;
            };
            return card;
        }

        private void UpdateCollapseOptionCardVisuals()
        {
            bool rowSelected = _collapseHoverRowRadio != null && _collapseHoverRowRadio.IsChecked == true;
            if (_collapseButtonCard != null)
            {
                _collapseButtonCard.Background = !rowSelected ? AccentSoftBrush : CardInsetBrush;
                _collapseButtonCard.BorderBrush = !rowSelected ? AccentBorderBrush : SettingsBorderBrush;
            }
            if (_collapseRowCard != null)
            {
                _collapseRowCard.Background = rowSelected ? AccentSoftBrush : CardInsetBrush;
                _collapseRowCard.BorderBrush = rowSelected ? AccentBorderBrush : SettingsBorderBrush;
            }
        }

        // =====================================================================
        // 4. 一键启动页 (launch)
        // =====================================================================

        private UIElement BuildLaunchPage()
        {
            StackPanel page = new StackPanel();

            Border intervalCard = CreateSectionCard(new Thickness(0, 0, 0, 14), new Thickness(18, 16, 18, 18));
            StackPanel intervalStack = new StackPanel();

            TextBlock intervalTitle = GlassTheme.CreateText("批量启动节奏", 14.5, false);
            intervalTitle.FontWeight = FontWeights.SemiBold;
            intervalStack.Children.Add(intervalTitle);

            TextBlock intervalSub = GlassTheme.CreateText(
                "点击分区标题栏上的「▶」按钮或托盘「一键启动」菜单时，按以下时间间隔依次拉起分区绑定的软件",
                11.5,
                true);
            intervalSub.Margin = new Thickness(0, 3, 0, 14);
            intervalSub.TextWrapping = TextWrapping.Wrap;
            intervalStack.Children.Add(intervalSub);

            _launchIntervalSlider = CreateSlider(
                0,
                3000,
                Math.Max(0, _config.LaunchIntervalMs),
                50,
                200,
                50);
            _launchIntervalValue = CreateValuePillText(((int)_launchIntervalSlider.Value).ToString() + " 毫秒");
            _launchIntervalSlider.ValueChanged += LaunchInterval_Changed;
            intervalStack.Children.Add(CreateFullSliderRow(
                "程序启动间隔",
                "多个大型软件同时冷启动时建议保留 300 ~ 800 毫秒间隔，减轻瞬时磁盘与 CPU 峰值",
                _launchIntervalSlider,
                _launchIntervalValue));

            intervalCard.Child = intervalStack;
            page.Children.Add(intervalCard);

            Border overviewCard = CreateSectionCard(new Thickness(0), new Thickness(18, 16, 18, 16));
            StackPanel overviewStack = new StackPanel();

            TextBlock ovTitle = GlassTheme.CreateText("各分区启动项总览", 14.5, false);
            ovTitle.FontWeight = FontWeights.SemiBold;
            overviewStack.Children.Add(ovTitle);

            TextBlock ovSub = GlassTheme.CreateText(
                "在桌面任意分区的图标上点击右键 → 选择「加入一键启动」，即可将该软件或文档绑定到指定分区",
                11.5,
                true);
            ovSub.Margin = new Thickness(0, 3, 0, 14);
            ovSub.TextWrapping = TextWrapping.Wrap;
            overviewStack.Children.Add(ovSub);

            _launchOverviewHost = new StackPanel();
            overviewStack.Children.Add(_launchOverviewHost);
            overviewCard.Child = overviewStack;
            page.Children.Add(overviewCard);

            RefreshLaunchOverview();
            return page;
        }

        public void RefreshLaunchPage()
        {
            RefreshNavBadges();
            if (string.Equals(_currentPage, "launch", StringComparison.Ordinal) &&
                _pageHost != null)
            {
                _pageHost.Content = WrapPageContainer(BuildLaunchPage());
            }
        }

        private void RefreshLaunchOverview()
        {
            RefreshNavBadges();
            if (_launchOverviewHost == null)
            {
                return;
            }

            _launchOverviewHost.Children.Clear();
            bool hasItems = false;

            if (_config.Regions != null)
            {
                foreach (RegionConfig region in _config.Regions)
                {
                    if (region == null || region.LaunchItems == null || region.LaunchItems.Count == 0)
                    {
                        continue;
                    }

                    hasItems = true;

                    Border groupCard = new Border();
                    groupCard.Margin = new Thickness(0, 0, 0, 10);
                    groupCard.Padding = new Thickness(14, 12, 14, 12);
                    groupCard.Background = CardInsetBrush;
                    groupCard.BorderBrush = SettingsBorderBrush;
                    groupCard.BorderThickness = new Thickness(1);
                    groupCard.CornerRadius = new CornerRadius(11);

                    StackPanel groupStack = new StackPanel();

                    Grid groupHeader = new Grid();
                    groupHeader.Margin = new Thickness(0, 0, 0, 8);
                    groupHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    groupHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    WrapPanel groupTitleWrap = new WrapPanel();
                    groupTitleWrap.VerticalAlignment = VerticalAlignment.Center;

                    TextBlock regionName = GlassTheme.CreateText(
                        string.IsNullOrWhiteSpace(region.Name) ? "未命名分区" : region.Name,
                        13.5,
                        false);
                    regionName.FontWeight = FontWeights.SemiBold;
                    regionName.VerticalAlignment = VerticalAlignment.Center;
                    regionName.Margin = new Thickness(0, 0, 8, 0);
                    groupTitleWrap.Children.Add(regionName);

                    Border countPill = CreatePillBadge(
                        region.LaunchItems.Count.ToString() + " 项",
                        GlassTheme.CreateBrush(28, 112, 208, 255),
                        GlassTheme.CreateBrush(56, 139, 226, 255),
                        AccentBrush);
                    groupTitleWrap.Children.Add(countPill);
                    Grid.SetColumn(groupTitleWrap, 0);
                    groupHeader.Children.Add(groupTitleWrap);

                    if (_desktop != null && region.HasValidLaunchItems())
                    {
                        Button runNow = CreateCompactButton("▶ 立即启动本组", ButtonKind.Primary);
                        runNow.Tag = region.Id;
                        runNow.Click += LaunchRegionNow_Click;
                        Grid.SetColumn(runNow, 1);
                        groupHeader.Children.Add(runNow);
                    }

                    groupStack.Children.Add(groupHeader);

                    for (int i = 0; i < region.LaunchItems.Count; i++)
                    {
                        DesktopItem item = region.LaunchItems[i];
                        if (item == null)
                        {
                            continue;
                        }

                        string displayName = item.Name;
                        if (string.IsNullOrEmpty(displayName))
                        {
                            displayName = string.IsNullOrEmpty(item.Path)
                                ? "未命名项目"
                                : Path.GetFileName(item.Path);
                        }

                        Border row = new Border();
                        row.Margin = new Thickness(0, 6, 0, 0);
                        row.Padding = new Thickness(11, 8, 11, 8);
                        row.Background = GlassTheme.CreateBrush(24, 255, 255, 255);
                        row.BorderBrush = GlassTheme.CreateBrush(24, 255, 255, 255);
                        row.BorderThickness = new Thickness(1);
                        row.CornerRadius = new CornerRadius(8);

                        Grid rowGrid = new Grid();
                        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        StackPanel info = new StackPanel();
                        info.VerticalAlignment = VerticalAlignment.Center;
                        info.Margin = new Thickness(0, 0, 10, 0);

                        TextBlock itemName = GlassTheme.CreateText(displayName, 12.5, false);
                        itemName.FontWeight = FontWeights.SemiBold;
                        itemName.TextTrimming = TextTrimming.CharacterEllipsis;
                        info.Children.Add(itemName);

                        if (!string.IsNullOrEmpty(item.Path))
                        {
                            TextBlock itemPath = GlassTheme.CreateText(item.Path, 11, true);
                            itemPath.Margin = new Thickness(0, 2, 0, 0);
                            itemPath.TextTrimming = TextTrimming.CharacterEllipsis;
                            itemPath.ToolTip = item.Path;
                            itemPath.Opacity = 0.75;
                            info.Children.Add(itemPath);
                        }

                        Button remove = CreateCompactButton("移除", ButtonKind.Danger);
                        remove.MinWidth = 56;
                        remove.Tag = item;
                        remove.Click += RemoveLaunchOverviewItem_Click;

                        Grid.SetColumn(info, 0);
                        Grid.SetColumn(remove, 1);
                        rowGrid.Children.Add(info);
                        rowGrid.Children.Add(remove);
                        row.Child = rowGrid;
                        groupStack.Children.Add(row);
                    }

                    groupCard.Child = groupStack;
                    _launchOverviewHost.Children.Add(groupCard);
                }
            }

            if (!hasItems)
            {
                _launchOverviewHost.Children.Add(CreateEmptyStateBox(
                    "尚未配置任何一键启动项",
                    "回到桌面，在任意分区内的软件图标上右键选择「加入一键启动」，即可在此集中管理与一键拉起。"));
            }
        }

        private void LaunchRegionNow_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            string regionId = button == null ? null : button.Tag as string;
            if (!string.IsNullOrEmpty(regionId) && _desktop != null)
            {
                _desktop.RequestLaunch(regionId);
            }
        }

        private void RemoveLaunchOverviewItem_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            DesktopItem item = button == null ? null : button.Tag as DesktopItem;
            if (item == null || _config.Regions == null)
            {
                return;
            }

            foreach (RegionConfig region in _config.Regions)
            {
                if (region != null && region.LaunchItems != null &&
                    region.LaunchItems.Remove(item))
                {
                    break;
                }
            }

            ConfigStore.Save(_config);
            if (_desktop != null)
            {
                _desktop.RefreshRegionLaunchButtons();
            }
            RefreshLaunchOverview();
        }

        private void LaunchInterval_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_launchIntervalValue == null)
            {
                return;
            }

            _config.LaunchIntervalMs = (int)Math.Round(e.NewValue, 0);
            _launchIntervalValue.Text = _config.LaunchIntervalMs.ToString() + " 毫秒";
            ConfigStore.Save(_config);
        }

        // =====================================================================
        // 5. 定时启动页 (schedule)
        // =====================================================================

        private UIElement BuildSchedulePage()
        {
            StackPanel page = new StackPanel();
            _scheduleFilterButtons.Clear();

            Border toolbarCard = CreateSectionCard(new Thickness(0, 0, 0, 14), new Thickness(18, 16, 18, 16));
            StackPanel toolbarStack = new StackPanel();

            Grid summary = new Grid();
            summary.Margin = new Thickness(0, 0, 0, 12);
            summary.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            summary.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel summaryText = new StackPanel();
            summaryText.VerticalAlignment = VerticalAlignment.Center;

            TextBlock heading = GlassTheme.CreateText("自动化任务计划", 14.5, false);
            heading.FontWeight = FontWeights.SemiBold;
            summaryText.Children.Add(heading);

            _scheduleCountText = GlassTheme.CreateText(GetScheduledTaskCountText(), 11.5, true);
            _scheduleCountText.Margin = new Thickness(0, 3, 0, 0);
            summaryText.Children.Add(_scheduleCountText);
            Grid.SetColumn(summaryText, 0);
            summary.Children.Add(summaryText);

            Button add = GlassTheme.CreateButton("+ 添加定时任务", ButtonKind.Primary);
            add.Height = 36;
            add.Padding = new Thickness(16, 0, 16, 0);
            add.Click += AddScheduledTask_Click;
            Grid.SetColumn(add, 1);
            summary.Children.Add(add);
            toolbarStack.Children.Add(summary);

            // 搜索栏 + 状态筛选胶囊
            Grid filterBar = new Grid();
            filterBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            filterBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid searchBox = CreateScheduleSearchBox();
            searchBox.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetColumn(searchBox, 0);
            filterBar.Children.Add(searchBox);

            StackPanel filterPills = new StackPanel();
            filterPills.Orientation = Orientation.Horizontal;
            filterPills.VerticalAlignment = VerticalAlignment.Center;
            filterPills.Children.Add(CreateScheduleFilterPill("全部", "all", new Thickness(0, 0, 6, 0)));
            filterPills.Children.Add(CreateScheduleFilterPill("已启用", "enabled", new Thickness(0, 0, 6, 0)));
            filterPills.Children.Add(CreateScheduleFilterPill("已暂停", "paused", new Thickness(0)));
            Grid.SetColumn(filterPills, 1);
            filterBar.Children.Add(filterPills);

            toolbarStack.Children.Add(filterBar);

            TextBlock hint = GlassTheme.CreateText(
                "任务按设定的本地时间准点触发；若配置了提前倒计时提醒，执行前将弹出悬浮窗供随时取消或立即执行。",
                11.5,
                true);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 10, 0, 0);
            hint.Opacity = 0.78;
            toolbarStack.Children.Add(hint);

            toolbarCard.Child = toolbarStack;
            page.Children.Add(toolbarCard);

            _scheduleList = new StackPanel();
            page.Children.Add(_scheduleList);

            UpdateScheduleFilterVisuals();
            RefreshScheduleList();
            return page;
        }

        private Button CreateScheduleFilterPill(string label, string filterKey, Thickness margin)
        {
            Button btn = CreateCompactButton(label, ButtonKind.Ghost);
            btn.Height = 34;
            btn.MinWidth = 58;
            btn.Margin = margin;
            btn.Tag = filterKey;
            btn.Click += delegate
            {
                _scheduleStatusFilter = filterKey;
                UpdateScheduleFilterVisuals();
                RefreshScheduleList();
            };
            _scheduleFilterButtons[filterKey] = btn;
            return btn;
        }

        private void UpdateScheduleFilterVisuals()
        {
            foreach (KeyValuePair<string, Button> pair in _scheduleFilterButtons)
            {
                bool active = string.Equals(pair.Key, _scheduleStatusFilter, StringComparison.Ordinal);
                pair.Value.Background = active ? AccentSoftBrush : GlassTheme.CreateBrush(16, 255, 255, 255);
                pair.Value.BorderBrush = active ? AccentBorderBrush : SettingsBorderBrush;
                pair.Value.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }

        public void RefreshSchedulePage()
        {
            RefreshNavBadges();
            if (string.Equals(_currentPage, "schedule", StringComparison.Ordinal) &&
                _pageHost != null)
            {
                _pageHost.Content = WrapPageContainer(BuildSchedulePage());
            }
        }

        public void ShowSchedulePage()
        {
            Navigate("schedule");

            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }

            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        private string GetScheduledTaskCountText()
        {
            int total = _config.ScheduledTasks == null ? 0 : _config.ScheduledTasks.Count;
            int enabledCount = 0;
            if (_config.ScheduledTasks != null)
            {
                for (int i = 0; i < _config.ScheduledTasks.Count; i++)
                {
                    if (_config.ScheduledTasks[i] != null && _config.ScheduledTasks[i].Enabled)
                    {
                        enabledCount++;
                    }
                }
            }
            return "共 " + total.ToString() + " 个计划任务 · " + enabledCount.ToString() + " 个启用中";
        }

        private void RefreshScheduleList()
        {
            RefreshNavBadges();
            if (_scheduleList == null)
            {
                return;
            }

            _scheduleList.Children.Clear();
            int totalCount = _config.ScheduledTasks == null ? 0 : _config.ScheduledTasks.Count;
            int visibleCount = 0;

            if (totalCount == 0)
            {
                _scheduleList.Children.Add(CreateEmptyStateBox(
                    "还没有创建定时任务",
                    "点击上方「+ 添加定时任务」可设置定时打开软件、网页、文档或执行自动关机。"));
                UpdateScheduleCountText(_scheduleCountText, totalCount, 0);
                return;
            }

            foreach (ScheduledTaskConfig task in _config.ScheduledTasks)
            {
                if (task != null && MatchesScheduleFilter(task) && MatchesScheduleSearch(task))
                {
                    _scheduleList.Children.Add(BuildScheduledTaskCard(task));
                    visibleCount++;
                }
            }

            if (visibleCount == 0)
            {
                _scheduleList.Children.Add(CreateEmptyStateBox(
                    "没有找到匹配的定时任务",
                    "请尝试清空搜索关键词或切换右侧状态筛选条件。"));
            }

            UpdateScheduleCountText(_scheduleCountText, totalCount, visibleCount);
        }

        private bool MatchesScheduleFilter(ScheduledTaskConfig task)
        {
            if (task == null)
            {
                return false;
            }
            if (string.Equals(_scheduleStatusFilter, "enabled", StringComparison.Ordinal))
            {
                return task.Enabled;
            }
            if (string.Equals(_scheduleStatusFilter, "paused", StringComparison.Ordinal))
            {
                return !task.Enabled;
            }
            return true;
        }

        private UIElement BuildScheduledTaskCard(ScheduledTaskConfig task)
        {
            Border card = CreateSectionCard(new Thickness(0, 0, 0, 10), new Thickness(15, 13, 15, 13));
            if (!task.Enabled)
            {
                card.Opacity = 0.86;
            }

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(CreateScheduleGlyph(task.Enabled));

            StackPanel info = new StackPanel();
            info.VerticalAlignment = VerticalAlignment.Center;
            info.Margin = new Thickness(13, 0, 14, 0);

            WrapPanel titleRow = new WrapPanel();
            titleRow.VerticalAlignment = VerticalAlignment.Center;

            TextBlock name = GlassTheme.CreateText(
                string.IsNullOrWhiteSpace(task.Name) ? "定时任务" : task.Name,
                14,
                false);
            name.FontWeight = FontWeights.SemiBold;
            name.VerticalAlignment = VerticalAlignment.Center;
            name.Margin = new Thickness(0, 0, 8, 0);
            titleRow.Children.Add(name);

            Border typeBadge = CreatePillBadge(
                GetTaskTypeLabel(task.TaskType),
                GlassTheme.CreateBrush(34, 112, 208, 255),
                GlassTheme.CreateBrush(68, 139, 226, 255),
                GlassTheme.TextPrimaryBrush);
            typeBadge.Margin = new Thickness(0, 0, 6, 0);
            titleRow.Children.Add(typeBadge);

            Border statusBadge = CreatePillBadge(
                task.Enabled ? "已启用" : "已暂停",
                task.Enabled
                    ? GlassTheme.CreateBrush(30, 83, 214, 142)
                    : GlassTheme.CreateBrush(30, 255, 112, 132),
                task.Enabled
                    ? GlassTheme.CreateBrush(64, 104, 226, 164)
                    : GlassTheme.CreateBrush(64, 255, 128, 146),
                task.Enabled
                    ? GlassTheme.CreateBrush(255, 168, 246, 204)
                    : GlassTheme.CreateBrush(255, 255, 182, 194));
            titleRow.Children.Add(statusBadge);
            info.Children.Add(titleRow);

            TextBlock schedule = GlassTheme.CreateText(DescribeSchedule(task), 12, false);
            schedule.Margin = new Thickness(0, 5, 0, 0);
            schedule.TextTrimming = TextTrimming.CharacterEllipsis;
            info.Children.Add(schedule);

            string targetText = GetTaskTargetText(task);
            if (targetText.Length > 0)
            {
                TextBlock target = GlassTheme.CreateText(targetText, 11, true);
                target.Margin = new Thickness(0, 3, 0, 0);
                target.TextTrimming = TextTrimming.CharacterEllipsis;
                target.ToolTip = targetText;
                target.Opacity = 0.74;
                info.Children.Add(target);
            }

            Grid.SetColumn(info, 1);
            row.Children.Add(info);

            StackPanel rightControls = new StackPanel();
            rightControls.Orientation = Orientation.Horizontal;
            rightControls.VerticalAlignment = VerticalAlignment.Center;

            CheckBox enabledSwitch = CreateSwitch(task.Enabled, ScheduleEnabled_Changed);
            enabledSwitch.Tag = task;
            enabledSwitch.ToolTip = task.Enabled ? "点击暂停此任务" : "点击启用此任务";
            enabledSwitch.Margin = new Thickness(0, 0, 12, 0);
            rightControls.Children.Add(enabledSwitch);

            Button edit = CreateCompactButton("编辑", ButtonKind.Ghost);
            edit.Tag = task;
            edit.Margin = new Thickness(0, 0, 6, 0);
            edit.Click += EditScheduledTask_Click;
            rightControls.Children.Add(edit);

            Button remove = CreateCompactButton("删除", ButtonKind.Danger);
            remove.Tag = task;
            remove.Click += RemoveScheduledTask_Click;
            rightControls.Children.Add(remove);

            Grid.SetColumn(rightControls, 2);
            row.Children.Add(rightControls);
            card.Child = row;
            return card;
        }

        private UIElement CreateScheduleGlyph(bool enabled)
        {
            Border glyph = new Border();
            glyph.Width = 44;
            glyph.Height = 44;
            glyph.CornerRadius = new CornerRadius(11);
            glyph.Background = enabled
                ? GlassTheme.CreateBrush(38, 112, 208, 255)
                : GlassTheme.CreateBrush(22, 255, 255, 255);
            glyph.BorderBrush = enabled
                ? GlassTheme.CreateBrush(58, 139, 226, 255)
                : GlassTheme.CreateBrush(34, 255, 255, 255);
            glyph.BorderThickness = new Thickness(1);
            glyph.VerticalAlignment = VerticalAlignment.Center;

            System.Windows.Shapes.Path clockIcon = CreateVectorIcon(
                IconSchedulePath,
                20,
                enabled ? AccentBrush : GlassTheme.TextSecondaryBrush);
            glyph.Child = clockIcon;
            return glyph;
        }

        private Grid CreateScheduleSearchBox()
        {
            Grid wrapper = new Grid();
            wrapper.Height = 34;

            TextBox input = new TextBox();
            input.Height = 34;
            input.Padding = new Thickness(34, 5, 28, 5);
            input.VerticalContentAlignment = VerticalAlignment.Center;
            input.Background = GlassTheme.InputBrush;
            input.BorderBrush = GlassTheme.InputBorderBrush;
            input.Foreground = GlassTheme.TextPrimaryBrush;
            input.CaretBrush = GlassTheme.TextPrimaryBrush;
            input.ToolTip = "搜索任务名称、目标路径、类型或执行计划";
            input.Text = _scheduleSearchText ?? "";
            input.Style = GetSettingsTextBoxStyle();
            wrapper.Children.Add(input);

            System.Windows.Shapes.Path searchIcon = CreateVectorIcon(
                IconSearchPath,
                14,
                GlassTheme.TextSecondaryBrush);
            searchIcon.HorizontalAlignment = HorizontalAlignment.Left;
            searchIcon.Margin = new Thickness(12, 0, 0, 0);
            searchIcon.IsHitTestVisible = false;
            wrapper.Children.Add(searchIcon);

            TextBlock placeholder = GlassTheme.CreateText(
                "搜索任务名称、路径或执行计划...",
                12,
                true);
            placeholder.Margin = new Thickness(35, 0, 28, 0);
            placeholder.VerticalAlignment = VerticalAlignment.Center;
            placeholder.IsHitTestVisible = false;
            placeholder.Opacity = 0.72;
            placeholder.Visibility = string.IsNullOrEmpty(input.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
            wrapper.Children.Add(placeholder);

            Button clearBtn = GlassTheme.CreateIconButton(
                "×",
                "清空搜索",
                delegate
                {
                    input.Text = "";
                    input.Focus();
                });
            clearBtn.Width = 26;
            clearBtn.Height = 26;
            clearBtn.FontSize = 14;
            clearBtn.HorizontalAlignment = HorizontalAlignment.Right;
            clearBtn.VerticalAlignment = VerticalAlignment.Center;
            clearBtn.Margin = new Thickness(0, 0, 4, 0);
            clearBtn.Visibility = string.IsNullOrEmpty(input.Text)
                ? Visibility.Collapsed
                : Visibility.Visible;
            wrapper.Children.Add(clearBtn);

            input.TextChanged += delegate(object sender, TextChangedEventArgs e)
            {
                bool empty = string.IsNullOrEmpty(input.Text);
                placeholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                clearBtn.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                ScheduleSearch_TextChanged(sender, e);
            };
            return wrapper;
        }

        private void ScheduleSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            TextBox input = sender as TextBox;
            _scheduleSearchText = input == null ? "" : (input.Text ?? "");
            RefreshScheduleList();
        }

        private bool MatchesScheduleSearch(ScheduledTaskConfig task)
        {
            string query = (_scheduleSearchText ?? "").Trim();
            if (task == null)
            {
                return false;
            }
            if (query.Length == 0)
            {
                return true;
            }

            return ContainsScheduleText(task.Name, query) ||
                ContainsScheduleText(task.Target, query) ||
                ContainsScheduleText(GetTaskTypeLabel(task.TaskType), query) ||
                ContainsScheduleText(DescribeSchedule(task), query);
        }

        private void UpdateScheduleCountText(TextBlock target, int totalCount, int visibleCount)
        {
            if (target == null)
            {
                return;
            }

            if (visibleCount < totalCount)
            {
                target.Text = "当前筛选显示 " + visibleCount.ToString() + " / 共 " + totalCount.ToString() + " 个任务";
            }
            else
            {
                target.Text = GetScheduledTaskCountText();
            }
        }

        private static bool ContainsScheduleText(string source, string query)
        {
            return !string.IsNullOrEmpty(source) &&
                source.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // =====================================================================
        // 6. 数据与备份页 (advanced)
        // =====================================================================

        private UIElement BuildAdvancedPage()
        {
            StackPanel page = new StackPanel();

            // 存储目录与程序维护卡片
            Border storageCard = CreateSectionCard(new Thickness(0, 0, 0, 14), new Thickness(18, 16, 18, 16));
            StackPanel storageStack = new StackPanel();

            Grid storageHeader = new Grid();
            storageHeader.Margin = new Thickness(0, 0, 0, 12);
            storageHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            storageHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel storageTitleWrap = new StackPanel();
            TextBlock storageTitle = GlassTheme.CreateText("配置存储与运行维护", 14.5, false);
            storageTitle.FontWeight = FontWeights.SemiBold;
            storageTitleWrap.Children.Add(storageTitle);

            TextBlock storageSub = GlassTheme.CreateText(
                "所有分区布局、启动项与定时计划均独立存放在用户漫游目录，升级或重装软件不会丢失配置",
                11.5,
                true);
            storageSub.Margin = new Thickness(0, 3, 0, 0);
            storageSub.TextWrapping = TextWrapping.Wrap;
            storageTitleWrap.Children.Add(storageSub);
            Grid.SetColumn(storageTitleWrap, 0);
            storageHeader.Children.Add(storageTitleWrap);

            Button restartBtn = CreateCompactButton("重启软件", ButtonKind.Ghost);
            restartBtn.Click += ReloadApplication_Click;
            Grid.SetColumn(restartBtn, 1);
            storageHeader.Children.Add(restartBtn);
            storageStack.Children.Add(storageHeader);

            storageStack.Children.Add(CreatePathActionRow(
                "配置文件",
                ConfigStore.ConfigPath,
                "打开配置目录",
                delegate { OpenDirectoryInExplorer(Path.GetDirectoryName(ConfigStore.ConfigPath)); }));

            storageStack.Children.Add(CreatePathActionRow(
                "备份目录",
                ConfigStore.BackupDirectory,
                "打开备份目录",
                delegate { OpenDirectoryInExplorer(ConfigStore.BackupDirectory); }));

            storageCard.Child = storageStack;
            page.Children.Add(storageCard);

            // 自动备份策略卡片
            Border policyCard = CreateSectionCard(new Thickness(0, 0, 0, 14), new Thickness(18, 16, 18, 18));
            StackPanel policyStack = new StackPanel();

            TextBlock policyTitle = GlassTheme.CreateText("自动备份策略", 14.5, false);
            policyTitle.FontWeight = FontWeights.SemiBold;
            policyStack.Children.Add(policyTitle);

            TextBlock policySub = GlassTheme.CreateText(
                "配置发生变动且达到间隔时长时自动生成快照，超出保留上限后自动轮转清理最旧的自动备份",
                11.5,
                true);
            policySub.Margin = new Thickness(0, 3, 0, 14);
            policySub.TextWrapping = TextWrapping.Wrap;
            policyStack.Children.Add(policySub);

            _backupIntervalSlider = CreateSlider(
                1, 168, Math.Max(1, _config.BackupIntervalHours), 1, 6, 1);
            _backupIntervalValue = CreateValuePillText(((int)_backupIntervalSlider.Value).ToString() + " 小时");
            _backupIntervalSlider.ValueChanged += BackupInterval_Changed;
            policyStack.Children.Add(CreateFullSliderRow(
                "自动备份间隔",
                "两次自动配置快照之间的最小间隔小时数（1 ~ 168 小时）",
                _backupIntervalSlider,
                _backupIntervalValue));

            policyStack.Children.Add(CreateRowDivider());

            _backupCountSlider = CreateSlider(
                1, 30, Math.Max(1, _config.BackupMaxCount), 1, 5, 1);
            _backupCountValue = CreateValuePillText(((int)_backupCountSlider.Value).ToString() + " 份");
            _backupCountSlider.ValueChanged += BackupCount_Changed;
            policyStack.Children.Add(CreateFullSliderRow(
                "最多保留自动备份",
                "仅限制自动快照数量，手动创建的备份永久保留不受影响",
                _backupCountSlider,
                _backupCountValue));

            policyCard.Child = policyStack;
            page.Children.Add(policyCard);

            // 备份快照管理卡片
            Border vaultCard = CreateSectionCard(new Thickness(0), new Thickness(18, 16, 18, 16));
            StackPanel vaultStack = new StackPanel();

            Grid vaultHeader = new Grid();
            vaultHeader.Margin = new Thickness(0, 0, 0, 12);
            vaultHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            vaultHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel vaultTitleStack = new StackPanel();
            TextBlock vaultTitle = GlassTheme.CreateText("备份快照恢复", 14.5, false);
            vaultTitle.FontWeight = FontWeights.SemiBold;
            vaultTitleStack.Children.Add(vaultTitle);

            TextBlock vaultSub = GlassTheme.CreateText(
                "误删分区或大改布局前建议手动存一份备份；点击「恢复」将替换当前配置并自动重启应用",
                11.5,
                true);
            vaultSub.Margin = new Thickness(0, 3, 0, 0);
            vaultSub.TextWrapping = TextWrapping.Wrap;
            vaultTitleStack.Children.Add(vaultSub);
            Grid.SetColumn(vaultTitleStack, 0);
            vaultHeader.Children.Add(vaultTitleStack);

            Button createBackup = GlassTheme.CreateButton("+ 新建手动备份", ButtonKind.Primary);
            createBackup.Height = 34;
            createBackup.Click += CreateManualBackup_Click;
            Grid.SetColumn(createBackup, 1);
            vaultHeader.Children.Add(createBackup);
            vaultStack.Children.Add(vaultHeader);

            _backupStatusBanner = new Border();
            _backupStatusBanner.Margin = new Thickness(0, 0, 0, 12);
            _backupStatusBanner.Padding = new Thickness(12, 8, 12, 8);
            _backupStatusBanner.CornerRadius = new CornerRadius(8);
            _backupStatusBanner.Background = GlassTheme.CreateBrush(28, 83, 214, 142);
            _backupStatusBanner.BorderBrush = GlassTheme.CreateBrush(64, 104, 226, 164);
            _backupStatusBanner.BorderThickness = new Thickness(1);
            _backupStatusBanner.Visibility = Visibility.Collapsed;

            _backupStatusText = GlassTheme.CreateText("已创建手动备份。", 12, false);
            _backupStatusBanner.Child = _backupStatusText;
            vaultStack.Children.Add(_backupStatusBanner);

            // 手动备份分栏
            vaultStack.Children.Add(CreateBackupSubHeader("手动备份（长期保留）", out _manualBackupCountBadge, false));
            _manualBackupHost = new StackPanel();
            _manualBackupHost.Margin = new Thickness(0, 6, 0, 14);
            vaultStack.Children.Add(_manualBackupHost);

            // 自动备份分栏
            vaultStack.Children.Add(CreateBackupSubHeader("自动备份（按策略轮转）", out _autoBackupCountBadge, true));
            _autoBackupHost = new StackPanel();
            _autoBackupHost.Margin = new Thickness(0, 6, 0, 0);
            vaultStack.Children.Add(_autoBackupHost);

            vaultCard.Child = vaultStack;
            page.Children.Add(vaultCard);

            RefreshBackupLists();
            return page;
        }

        private static UIElement CreatePathActionRow(
            string label,
            string fullPath,
            string actionLabel,
            Action onClick)
        {
            Border box = new Border();
            box.Margin = new Thickness(0, 6, 0, 0);
            box.Padding = new Thickness(12, 9, 12, 9);
            box.CornerRadius = new CornerRadius(9);
            box.Background = CardInsetBrush;
            box.BorderBrush = SettingsBorderBrush;
            box.BorderThickness = new Thickness(1);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock tag = GlassTheme.CreateText(label, 12, true);
            tag.FontWeight = FontWeights.SemiBold;
            tag.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(tag, 0);
            grid.Children.Add(tag);

            TextBlock pathText = GlassTheme.CreateText(fullPath ?? "", 11.5, false);
            pathText.VerticalAlignment = VerticalAlignment.Center;
            pathText.Margin = new Thickness(4, 0, 12, 0);
            pathText.TextTrimming = TextTrimming.CharacterEllipsis;
            pathText.ToolTip = fullPath;
            pathText.Opacity = 0.9;
            Grid.SetColumn(pathText, 1);
            grid.Children.Add(pathText);

            Button openBtn = CreateCompactButton(actionLabel, ButtonKind.Ghost);
            openBtn.Click += delegate
            {
                if (onClick != null)
                {
                    onClick();
                }
            };
            Grid.SetColumn(openBtn, 2);
            grid.Children.Add(openBtn);

            box.Child = grid;
            return box;
        }

        private static UIElement CreateBackupSubHeader(string title, out TextBlock badgeText, bool topDivider)
        {
            StackPanel wrap = new StackPanel();
            if (topDivider)
            {
                Border line = new Border();
                line.Height = 1;
                line.Background = SettingsDividerBrush;
                line.Margin = new Thickness(0, 0, 0, 12);
                wrap.Children.Add(line);
            }

            WrapPanel row = new WrapPanel();
            row.VerticalAlignment = VerticalAlignment.Center;

            TextBlock label = GlassTheme.CreateText(title, 13, false);
            label.FontWeight = FontWeights.SemiBold;
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(label);

            Border pill = new Border();
            pill.Padding = new Thickness(7, 1, 7, 1);
            pill.CornerRadius = new CornerRadius(8);
            pill.Background = GlassTheme.CreateBrush(24, 255, 255, 255);
            pill.BorderBrush = SettingsBorderBrush;
            pill.BorderThickness = new Thickness(1);
            pill.VerticalAlignment = VerticalAlignment.Center;

            badgeText = GlassTheme.CreateText("0 份", 10.5, true);
            pill.Child = badgeText;
            row.Children.Add(pill);

            wrap.Children.Add(row);
            return wrap;
        }

        private static void OpenDirectoryInExplorer(string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
            {
                return;
            }

            try
            {
                if (!Directory.Exists(directoryPath))
                {
                    Directory.CreateDirectory(directoryPath);
                }

                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + directoryPath + "\"")
                {
                    UseShellExecute = true
                });
            }
            catch
            {
            }
        }

        private sealed class BackupFile
        {
            public string Path;
            public DateTime Time;
            public long SizeBytes;
        }

        private void RefreshBackupLists()
        {
            List<BackupFile> manuals = GetBackupFiles("manual_*.json");
            List<BackupFile> autos = GetBackupFiles("config_*.json");

            if (_manualBackupCountBadge != null)
            {
                _manualBackupCountBadge.Text = manuals.Count.ToString() + " 份";
            }
            if (_autoBackupCountBadge != null)
            {
                _autoBackupCountBadge.Text = autos.Count.ToString() + " 份";
            }

            if (_manualBackupHost != null)
            {
                _manualBackupHost.Children.Clear();
                FillBackupList(_manualBackupHost, manuals, false);
            }

            if (_autoBackupHost != null)
            {
                _autoBackupHost.Children.Clear();
                FillBackupList(_autoBackupHost, autos, true);
            }
        }

        private static List<BackupFile> GetBackupFiles(string pattern)
        {
            List<BackupFile> result = new List<BackupFile>();
            if (!Directory.Exists(ConfigStore.BackupDirectory))
            {
                return result;
            }

            string[] paths = Directory.GetFiles(ConfigStore.BackupDirectory, pattern);
            for (int i = 0; i < paths.Length; i++)
            {
                try
                {
                    FileInfo info = new FileInfo(paths[i]);
                    result.Add(new BackupFile
                    {
                        Path = info.FullName,
                        Time = info.LastWriteTime,
                        SizeBytes = info.Length
                    });
                }
                catch
                {
                }
            }

            result.Sort(delegate(BackupFile left, BackupFile right)
            {
                return right.Time.CompareTo(left.Time);
            });
            return result;
        }

        private void FillBackupList(StackPanel host, List<BackupFile> backups, bool isAuto)
        {
            if (backups == null || backups.Count == 0)
            {
                Border emptyBox = new Border();
                emptyBox.Padding = new Thickness(14, 10, 14, 10);
                emptyBox.CornerRadius = new CornerRadius(9);
                emptyBox.Background = CardInsetBrush;
                emptyBox.BorderBrush = SettingsDividerBrush;
                emptyBox.BorderThickness = new Thickness(1);
                emptyBox.Child = GlassTheme.CreateText(
                    isAuto ? "暂无自动备份记录。" : "暂无手动备份，可点击右上角「+ 新建手动备份」创建。",
                    12,
                    true);
                host.Children.Add(emptyBox);
                return;
            }

            for (int i = 0; i < backups.Count; i++)
            {
                host.Children.Add(BuildBackupCard(backups[i], isAuto));
            }
        }

        private UIElement BuildBackupCard(BackupFile backup, bool isAuto)
        {
            Border card = new Border();
            card.Margin = new Thickness(0, 0, 0, 7);
            card.Padding = new Thickness(13, 10, 13, 10);
            card.Background = CardInsetBrush;
            card.BorderBrush = SettingsBorderBrush;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(9);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel info = new StackPanel();
            info.VerticalAlignment = VerticalAlignment.Center;
            info.Margin = new Thickness(0, 0, 10, 0);

            WrapPanel topLine = new WrapPanel();
            topLine.VerticalAlignment = VerticalAlignment.Center;

            TextBlock time = GlassTheme.CreateText(backup.Time.ToString("yyyy-MM-dd HH:mm:ss"), 13, false);
            time.FontWeight = FontWeights.SemiBold;
            time.Margin = new Thickness(0, 0, 8, 0);
            topLine.Children.Add(time);

            Border typePill = CreatePillBadge(
                isAuto ? "自动快照" : "手动备份",
                isAuto
                    ? GlassTheme.CreateBrush(24, 255, 255, 255)
                    : GlassTheme.CreateBrush(30, 112, 208, 255),
                isAuto
                    ? SettingsBorderBrush
                    : GlassTheme.CreateBrush(64, 139, 226, 255),
                isAuto ? GlassTheme.TextSecondaryBrush : AccentBrush);
            topLine.Children.Add(typePill);
            info.Children.Add(topLine);

            double kb = Math.Max(0.1, backup.SizeBytes / 1024.0);
            TextBlock fileMeta = GlassTheme.CreateText(
                Path.GetFileName(backup.Path) + "  ·  " + kb.ToString("0.0") + " KB",
                11,
                true);
            fileMeta.Margin = new Thickness(0, 3, 0, 0);
            fileMeta.Opacity = 0.74;
            info.Children.Add(fileMeta);

            Grid.SetColumn(info, 0);
            grid.Children.Add(info);

            Button restore = CreateCompactButton("恢复", ButtonKind.Primary);
            restore.MinWidth = 68;
            restore.Margin = new Thickness(0, 0, 6, 0);
            restore.Tag = backup.Path;
            restore.Click += RestoreBackup_Click;
            Grid.SetColumn(restore, 1);
            grid.Children.Add(restore);

            Button delete = CreateCompactButton("删除", ButtonKind.Danger);
            delete.MinWidth = 68;
            delete.Tag = backup.Path;
            delete.Click += DeleteBackup_Click;
            Grid.SetColumn(delete, 2);
            grid.Children.Add(delete);

            card.Child = grid;
            return card;
        }

        private void CreateManualBackup_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!Directory.Exists(ConfigStore.BackupDirectory))
                {
                    Directory.CreateDirectory(ConfigStore.BackupDirectory);
                }

                ConfigStore.Save(_config);
                string content = File.ReadAllText(ConfigStore.ConfigPath);
                string name = "manual_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".json";
                string path = Path.Combine(ConfigStore.BackupDirectory, name);
                File.WriteAllText(path, content, new UTF8Encoding(false));

                ShowBackupStatus("已创建手动备份：" + name, false);
                RefreshBackupLists();
            }
            catch
            {
                ShowBackupStatus("创建备份失败，请检查备份目录读写权限。", true);
            }
        }

        private void ShowBackupStatus(string message, bool isError)
        {
            if (_backupStatusBanner == null || _backupStatusText == null)
            {
                return;
            }

            _backupStatusText.Text = message;
            _backupStatusBanner.Background = isError
                ? GlassTheme.CreateBrush(32, 255, 92, 122)
                : GlassTheme.CreateBrush(28, 83, 214, 142);
            _backupStatusBanner.BorderBrush = isError
                ? GlassTheme.CreateBrush(74, 255, 118, 151)
                : GlassTheme.CreateBrush(64, 104, 226, 164);
            _backupStatusBanner.Visibility = Visibility.Visible;
        }

        private void RestoreBackup_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            string path = button == null ? null : button.Tag as string;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }

            MessageBoxResult confirm = MessageBox.Show(
                "确定要恢复备份文件「" + Path.GetFileName(path) + "」吗？\n恢复后 GhostDesk 将自动重启以应用该配置。",
                "GhostDesk 恢复备份",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                File.Copy(path, ConfigStore.ConfigPath, true);
            }
            catch
            {
                ShowBackupStatus("恢复备份失败，无法写入配置文件。", true);
                return;
            }

            if (_reloadApplication != null)
            {
                _restoreInProgress = true;
                RestoreExplorerHiddenBeforeRestart();
                _reloadApplication();
            }
        }

        /// <summary>
        /// 重启或恢复备份前先还原资源管理器「显示隐藏文件」原值：
        /// 若重启后新配置仍开启 ShowHiddenFiles，AppController 启动时会自动再次打开；
        /// 若恢复到的备份关闭了 ShowHiddenFiles，则不会遗留系统隐藏文件外露。
        /// </summary>
        private void RestoreExplorerHiddenBeforeRestart()
        {
            try
            {
                if (_config != null && _config.ShowHiddenFiles)
                {
                    int original = 2;
                    if (_config.ExplorerHiddenOriginal.HasValue &&
                        _config.ExplorerHiddenOriginal.Value != 0)
                    {
                        original = _config.ExplorerHiddenOriginal.Value;
                    }

                    StorageSafety.SetExplorerHidden(original);
                }
            }
            catch
            {
            }
        }

        private void DeleteBackup_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            string path = button == null ? null : button.Tag as string;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }

            try
            {
                File.Delete(path);
            }
            catch
            {
            }

            RefreshBackupLists();
        }

        // =====================================================================
        // 7. 关于软件页 (about)
        // =====================================================================

        private UIElement BuildAboutPage()
        {
            StackPanel page = new StackPanel();

            Border heroCard = CreateSectionCard(new Thickness(0, 0, 0, 14), new Thickness(28, 28, 28, 24));
            StackPanel hero = new StackPanel();
            hero.HorizontalAlignment = HorizontalAlignment.Center;

            UIElement emblem = CreateBrandEmblem(68);
            FrameworkElement emblemFe = emblem as FrameworkElement;
            if (emblemFe != null)
            {
                emblemFe.HorizontalAlignment = HorizontalAlignment.Center;
                emblemFe.Margin = new Thickness(0, 0, 0, 14);
            }
            hero.Children.Add(emblem);

            TextBlock name = GlassTheme.CreateText("GhostDesk", 26, false);
            name.FontWeight = FontWeights.Bold;
            name.HorizontalAlignment = HorizontalAlignment.Center;
            hero.Children.Add(name);

            Border versionBadge = CreatePillBadge(
                "当前版本 v" + AppInfo.Version,
                GlassTheme.CreateBrush(34, 112, 208, 255),
                GlassTheme.CreateBrush(76, 139, 226, 255),
                AccentBrush);
            versionBadge.HorizontalAlignment = HorizontalAlignment.Center;
            versionBadge.Margin = new Thickness(0, 8, 0, 12);
            hero.Children.Add(versionBadge);

            TextBlock desc = GlassTheme.CreateText(
                "面向 Windows 11 的轻量级桌面玻璃分区收纳工具。\n不搬动源文件 · 原地隐藏桌面图标 · 光标移开柔和渐隐 · 让壁纸重归纯粹。",
                12.5,
                true);
            desc.TextAlignment = TextAlignment.Center;
            desc.TextWrapping = TextWrapping.Wrap;
            desc.MaxWidth = 520;
            hero.Children.Add(desc);

            WrapPanel links = new WrapPanel();
            links.HorizontalAlignment = HorizontalAlignment.Center;
            links.Margin = new Thickness(0, 20, 0, 0);

            Button checkUpdate = GlassTheme.CreateButton("检查版本更新", ButtonKind.Primary);
            checkUpdate.Margin = new Thickness(0, 0, 10, 6);
            checkUpdate.Click += CheckForUpdates_Click;
            links.Children.Add(checkUpdate);

            Button github = GlassTheme.CreateButton("GitHub 仓库", ButtonKind.Ghost);
            github.Margin = new Thickness(0, 0, 10, 6);
            github.Click += OpenGitHub_Click;
            links.Children.Add(github);

            Button releases = GlassTheme.CreateButton("更新日志", ButtonKind.Ghost);
            releases.Margin = new Thickness(0, 0, 10, 6);
            releases.Click += OpenRelease_Click;
            links.Children.Add(releases);

            Button safetyBtn = GlassTheme.CreateButton("收纳安全说明", ButtonKind.Ghost);
            safetyBtn.Margin = new Thickness(0, 0, 0, 6);
            safetyBtn.Click += delegate { ShowNotes(); };
            links.Children.Add(safetyBtn);

            hero.Children.Add(links);
            heroCard.Child = hero;
            page.Children.Add(heroCard);

            // 核心收纳机制摘要双列卡
            UniformGrid pillars = new UniformGrid();
            pillars.Columns = 2;
            pillars.Margin = new Thickness(0, 0, 0, 14);
            pillars.Children.Add(CreateFeatureInfoCard(
                "零搬移文件安全承诺",
                "桌面文件仅切换系统隐藏属性，桌面外路径仅生成代管 .lnk 引用，绝不把您的原始文件塞进私有黑盒目录。",
                new Thickness(0, 0, 7, 0)));
            pillars.Children.Add(CreateFeatureInfoCard(
                "纯净无钩子桌面共生",
                "不劫持 Win+D 系统热键、不注入资源管理器进程、全屏游戏与截图工具运行时智能避让。",
                new Thickness(7, 0, 0, 0)));
            page.Children.Add(pillars);

            // 支持作者卡片
            Border supportCard = CreateSectionCard(new Thickness(0), new Thickness(22, 18, 22, 18));
            Grid supportGrid = new Grid();
            supportGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            supportGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel supportInfo = new StackPanel();
            supportInfo.VerticalAlignment = VerticalAlignment.Center;
            supportInfo.Margin = new Thickness(0, 0, 16, 0);

            TextBlock supportTitle = GlassTheme.CreateText("支持作者持续打磨", 14.5, false);
            supportTitle.FontWeight = FontWeights.SemiBold;
            supportInfo.Children.Add(supportTitle);

            TextBlock supportText = GlassTheme.CreateText(
                "如果 GhostDesk 让你的日常桌面更清爽顺手，欢迎请作者喝一杯咖啡。",
                12,
                true);
            supportText.Margin = new Thickness(0, 4, 0, 0);
            supportText.TextWrapping = TextWrapping.Wrap;
            supportInfo.Children.Add(supportText);
            Grid.SetColumn(supportInfo, 0);
            supportGrid.Children.Add(supportInfo);

            StackPanel supportActions = new StackPanel();
            supportActions.Orientation = Orientation.Horizontal;
            supportActions.VerticalAlignment = VerticalAlignment.Center;

            Button contact = GlassTheme.CreateButton("联系作者", ButtonKind.Ghost);
            contact.Margin = new Thickness(0, 0, 10, 0);
            contact.VerticalAlignment = VerticalAlignment.Center;
            contact.Click += Contact_Click;
            supportActions.Children.Add(contact);

            Button donate = GlassTheme.CreateButton("请作者喝一杯", ButtonKind.Primary);
            donate.VerticalAlignment = VerticalAlignment.Center;
            donate.Click += Donate_Click;
            supportActions.Children.Add(donate);

            Grid.SetColumn(supportActions, 1);
            supportGrid.Children.Add(supportActions);

            supportCard.Child = supportGrid;
            page.Children.Add(supportCard);

            return page;
        }

        private static UIElement CreateFeatureInfoCard(string title, string text, Thickness margin)
        {
            Border card = CreateSectionCard(margin, new Thickness(16, 14, 16, 14));
            StackPanel stack = new StackPanel();

            TextBlock heading = GlassTheme.CreateText(title, 13.5, false);
            heading.FontWeight = FontWeights.SemiBold;
            stack.Children.Add(heading);

            TextBlock body = GlassTheme.CreateText(text, 11.5, true);
            body.Margin = new Thickness(0, 5, 0, 0);
            body.TextWrapping = TextWrapping.Wrap;
            stack.Children.Add(body);

            card.Child = stack;
            return card;
        }

        // =====================================================================
        // 通用组件构建器与样式
        // =====================================================================

        private static Border CreateSectionCard(Thickness margin, Thickness padding)
        {
            Border card = new Border();
            card.Margin = margin;
            card.Padding = padding;
            card.Background = CardSurfaceBrush;
            card.BorderBrush = SettingsBorderBrush;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(12);
            return card;
        }

        private static Border CreateRowDivider()
        {
            Border divider = new Border();
            divider.Height = 1;
            divider.Background = SettingsDividerBrush;
            divider.Margin = new Thickness(0, 12, 0, 12);
            return divider;
        }

        private static Border CreatePillBadge(string text, Brush background, Brush borderBrush, Brush foreground)
        {
            Border badge = new Border();
            badge.Padding = new Thickness(8, 2, 8, 2);
            badge.CornerRadius = new CornerRadius(6);
            badge.Background = background;
            badge.BorderBrush = borderBrush;
            badge.BorderThickness = new Thickness(1);
            badge.VerticalAlignment = VerticalAlignment.Center;

            TextBlock label = GlassTheme.CreateText(text, 10.5, false);
            label.Foreground = foreground ?? GlassTheme.TextPrimaryBrush;
            label.FontWeight = FontWeights.SemiBold;
            label.HorizontalAlignment = HorizontalAlignment.Center;
            badge.Child = label;
            return badge;
        }

        private static Border CreateEmptyStateBox(string title, string subtitle)
        {
            Border box = new Border();
            box.Padding = new Thickness(24, 26, 24, 26);
            box.CornerRadius = new CornerRadius(11);
            box.Background = CardInsetBrush;
            box.BorderBrush = SettingsDividerBrush;
            box.BorderThickness = new Thickness(1);

            StackPanel stack = new StackPanel();
            stack.HorizontalAlignment = HorizontalAlignment.Center;

            TextBlock heading = GlassTheme.CreateText(title, 13.5, false);
            heading.FontWeight = FontWeights.SemiBold;
            heading.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(heading);

            TextBlock sub = GlassTheme.CreateText(subtitle, 12, true);
            sub.Margin = new Thickness(0, 6, 0, 0);
            sub.TextAlignment = TextAlignment.Center;
            sub.TextWrapping = TextWrapping.Wrap;
            sub.MaxWidth = 460;
            stack.Children.Add(sub);

            box.Child = stack;
            return box;
        }

        private static Border CreateTipBanner(string text)
        {
            Border banner = new Border();
            banner.Padding = new Thickness(14, 11, 14, 11);
            banner.CornerRadius = new CornerRadius(10);
            banner.Background = GlassTheme.CreateBrush(22, 112, 208, 255);
            banner.BorderBrush = GlassTheme.CreateBrush(48, 139, 226, 255);
            banner.BorderThickness = new Thickness(1);

            TextBlock block = GlassTheme.CreateText(text, 11.5, true);
            block.Foreground = GlassTheme.CreateBrush(230, 220, 240, 255);
            block.TextWrapping = TextWrapping.Wrap;
            banner.Child = block;
            return banner;
        }

        private static Grid CreateSettingToggleRow(string title, string description, CheckBox toggle)
        {
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel info = new StackPanel();
            info.VerticalAlignment = VerticalAlignment.Center;
            info.Margin = new Thickness(0, 0, 18, 0);

            TextBlock heading = GlassTheme.CreateText(title, 13.5, false);
            heading.FontWeight = FontWeights.SemiBold;
            info.Children.Add(heading);

            if (!string.IsNullOrEmpty(description))
            {
                TextBlock desc = GlassTheme.CreateText(description, 11.5, true);
                desc.Margin = new Thickness(0, 3, 0, 0);
                desc.TextWrapping = TextWrapping.Wrap;
                info.Children.Add(desc);
            }

            Grid.SetColumn(info, 0);
            row.Children.Add(info);

            toggle.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(toggle, 1);
            row.Children.Add(toggle);
            return row;
        }

        private static Border CreateCompactSliderCard(
            string title,
            string description,
            Slider slider,
            TextBlock valueText,
            Thickness margin)
        {
            Border card = new Border();
            card.Margin = margin;
            card.Padding = new Thickness(14, 12, 14, 12);
            card.CornerRadius = new CornerRadius(10);
            card.Background = CardInsetBrush;
            card.BorderBrush = SettingsBorderBrush;
            card.BorderThickness = new Thickness(1);

            StackPanel wrap = new StackPanel();

            Grid top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock heading = GlassTheme.CreateText(title, 13, false);
            heading.FontWeight = FontWeights.SemiBold;
            heading.VerticalAlignment = VerticalAlignment.Center;
            heading.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(heading, 0);
            top.Children.Add(heading);

            Border pill = new Border();
            pill.Padding = new Thickness(9, 2, 9, 2);
            pill.CornerRadius = new CornerRadius(7);
            pill.Background = AccentSoftBrush;
            pill.BorderBrush = AccentBorderBrush;
            pill.BorderThickness = new Thickness(1);
            pill.VerticalAlignment = VerticalAlignment.Center;
            pill.MinWidth = 68;
            pill.Child = valueText;
            Grid.SetColumn(pill, 1);
            top.Children.Add(pill);

            wrap.Children.Add(top);

            slider.Width = double.NaN;
            slider.HorizontalAlignment = HorizontalAlignment.Stretch;
            slider.Margin = new Thickness(0, 10, 0, 0);
            wrap.Children.Add(slider);

            if (!string.IsNullOrEmpty(description))
            {
                TextBlock sub = GlassTheme.CreateText(description, 11, true);
                sub.Margin = new Thickness(0, 7, 0, 0);
                sub.Opacity = 0.82;
                sub.TextWrapping = TextWrapping.Wrap;
                wrap.Children.Add(sub);
            }

            card.Child = wrap;
            return card;
        }

        private static StackPanel CreateFullSliderRow(
            string title,
            string description,
            Slider slider,
            TextBlock valueText)
        {
            StackPanel wrap = new StackPanel();

            Grid top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel labels = new StackPanel();
            labels.Margin = new Thickness(0, 0, 14, 0);

            TextBlock heading = GlassTheme.CreateText(title, 13.5, false);
            heading.FontWeight = FontWeights.SemiBold;
            labels.Children.Add(heading);

            if (!string.IsNullOrEmpty(description))
            {
                TextBlock sub = GlassTheme.CreateText(description, 11.5, true);
                sub.Margin = new Thickness(0, 2, 0, 0);
                sub.TextWrapping = TextWrapping.Wrap;
                labels.Children.Add(sub);
            }

            Grid.SetColumn(labels, 0);
            top.Children.Add(labels);

            Border pill = new Border();
            pill.Padding = new Thickness(10, 3, 10, 3);
            pill.CornerRadius = new CornerRadius(7);
            pill.Background = CardInsetBrush;
            pill.BorderBrush = SettingsBorderBrush;
            pill.BorderThickness = new Thickness(1);
            pill.VerticalAlignment = VerticalAlignment.Center;
            pill.MinWidth = 68;
            pill.Child = valueText;
            Grid.SetColumn(pill, 1);
            top.Children.Add(pill);

            wrap.Children.Add(top);

            slider.Margin = new Thickness(0, 8, 0, 0);
            wrap.Children.Add(slider);
            return wrap;
        }

        private static TextBlock CreateValuePillText(string text)
        {
            TextBlock tb = GlassTheme.CreateText(text, 12.5, false);
            tb.FontWeight = FontWeights.SemiBold;
            tb.Foreground = AccentBrush;
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            return tb;
        }

        private static Grid CreateTwoColumnParameterGrid()
        {
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            return grid;
        }

        private static void AddParameterCell(
            Grid grid,
            int row,
            int column,
            string label,
            string hint,
            Slider slider,
            TextBox box,
            string unit)
        {
            Border cell = new Border();
            cell.Margin = new Thickness(0, 0, 0, 10);
            cell.Padding = new Thickness(13, 10, 13, 10);
            cell.CornerRadius = new CornerRadius(10);
            cell.Background = CardInsetBrush;
            cell.BorderBrush = SettingsBorderBrush;
            cell.BorderThickness = new Thickness(1);
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);

            StackPanel stack = new StackPanel();

            TextBlock caption = GlassTheme.CreateText(label, 12.5, false);
            caption.FontWeight = FontWeights.SemiBold;
            stack.Children.Add(caption);

            if (!string.IsNullOrEmpty(hint))
            {
                TextBlock desc = GlassTheme.CreateText(hint, 10.5, true);
                desc.Margin = new Thickness(0, 2, 0, 6);
                desc.Opacity = 0.76;
                desc.TextTrimming = TextTrimming.CharacterEllipsis;
                desc.ToolTip = hint;
                stack.Children.Add(desc);
            }

            Grid controlLine = new Grid();
            controlLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            controlLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            controlLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            if (slider != null)
            {
                slider.Width = double.NaN;
                slider.HorizontalAlignment = HorizontalAlignment.Stretch;
                slider.Margin = new Thickness(0, 0, 10, 0);
                Grid.SetColumn(slider, 0);
                controlLine.Children.Add(slider);
            }

            Grid.SetColumn(box, 1);
            controlLine.Children.Add(box);

            TextBlock unitText = GlassTheme.CreateText(unit, 11.5, true);
            unitText.VerticalAlignment = VerticalAlignment.Center;
            unitText.Margin = new Thickness(5, 0, 0, 0);
            unitText.MinWidth = 16;
            Grid.SetColumn(unitText, 2);
            controlLine.Children.Add(unitText);

            stack.Children.Add(controlLine);
            cell.Child = stack;
            grid.Children.Add(cell);
        }

        private static Button CreateCompactButton(string text, ButtonKind kind)
        {
            Button button = GlassTheme.CreateButton(text, kind);
            button.Height = 30;
            button.MinWidth = 62;
            button.FontSize = 12;
            button.Padding = new Thickness(11, 0, 11, 0);
            if (kind == ButtonKind.Danger)
            {
                button.Background = GlassTheme.DangerBrush;
            }
            return button;
        }

        private static Button CreateIconActionButton(
            Geometry iconGeometry,
            string text,
            string tooltip,
            Action onClick)
        {
            Button btn = GlassTheme.CreateButton(string.Empty, ButtonKind.Ghost);
            btn.Height = 34;
            btn.MinWidth = 0;
            btn.Padding = new Thickness(12, 0, 13, 0);
            btn.ToolTip = tooltip;

            StackPanel content = new StackPanel();
            content.Orientation = Orientation.Horizontal;
            content.VerticalAlignment = VerticalAlignment.Center;

            if (iconGeometry != null)
            {
                System.Windows.Shapes.Path glyph = new System.Windows.Shapes.Path();
                glyph.Data = iconGeometry;
                glyph.Fill = AccentBrush;
                glyph.Stretch = Stretch.Uniform;
                glyph.Width = 15;
                glyph.Height = 15;
                glyph.VerticalAlignment = VerticalAlignment.Center;
                glyph.Margin = new Thickness(0, 0, 6, 0);
                content.Children.Add(glyph);
            }

            TextBlock label = GlassTheme.CreateText(text, 12.5, false);
            label.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(label);

            btn.Content = content;
            btn.Click += delegate
            {
                if (onClick != null)
                {
                    onClick();
                }
            };
            return btn;
        }

        private static System.Windows.Shapes.Path CreateVectorIcon(string pathData, double size, Brush fill)
        {
            System.Windows.Shapes.Path path = new System.Windows.Shapes.Path();
            path.Width = size;
            path.Height = size;
            path.Stretch = Stretch.Uniform;
            path.Fill = fill;
            path.HorizontalAlignment = HorizontalAlignment.Center;
            path.VerticalAlignment = VerticalAlignment.Center;
            try
            {
                path.Data = Geometry.Parse(pathData);
            }
            catch
            {
            }
            return path;
        }

        private CheckBox CreateSwitch(bool isChecked, RoutedEventHandler changed)
        {
            CheckBox sw = new CheckBox();
            sw.Style = GetSettingsSwitchStyle();
            sw.IsChecked = isChecked;
            sw.Cursor = Cursors.Hand;
            sw.FocusVisualStyle = null;
            if (changed != null)
            {
                sw.Checked += changed;
                sw.Unchecked += changed;
            }
            return sw;
        }

        private RadioButton CreateRadioButton(string text)
        {
            RadioButton radioButton = new RadioButton();
            radioButton.Content = text;
            radioButton.FontSize = 13;
            radioButton.Cursor = Cursors.Hand;
            radioButton.Style = GetSettingsRadioButtonStyle();
            return radioButton;
        }

        private Slider CreateSlider(
            double minimum,
            double maximum,
            double value,
            double smallChange,
            double largeChange,
            double tickFrequency)
        {
            Slider slider = new Slider();
            slider.Minimum = minimum;
            slider.Maximum = maximum;
            slider.Value = value;
            slider.SmallChange = smallChange;
            slider.LargeChange = largeChange;
            slider.TickFrequency = tickFrequency;
            slider.IsSnapToTickEnabled = true;
            slider.IsMoveToPointEnabled = true;
            slider.Cursor = Cursors.Hand;
            slider.Style = GetSettingsSliderStyle();
            return slider;
        }

        private Slider CreateDockSlider(
            double value,
            double min,
            double max,
            double step,
            TextBox box)
        {
            Slider slider = new Slider();
            slider.Minimum = min;
            slider.Maximum = max;
            slider.SmallChange = step;
            slider.LargeChange = step * 5.0;
            slider.TickFrequency = step;
            slider.IsSnapToTickEnabled = true;
            slider.IsMoveToPointEnabled = true;
            slider.Cursor = Cursors.Hand;
            slider.Style = GetSettingsSliderStyle();
            slider.VerticalAlignment = VerticalAlignment.Center;
            slider.Tag = box;
            slider.Value = Math.Max(min, Math.Min(max, value));
            slider.ValueChanged += DockSlider_Changed;
            return slider;
        }

        private Slider CreateMaterialSlider(double value, TextBox box)
        {
            Slider slider = new Slider();
            slider.Minimum = 0;
            slider.Maximum = 100;
            slider.SmallChange = 1;
            slider.LargeChange = 10;
            slider.TickFrequency = 1;
            slider.IsSnapToTickEnabled = true;
            slider.IsMoveToPointEnabled = true;
            slider.Cursor = Cursors.Hand;
            slider.Style = GetSettingsSliderStyle();
            slider.VerticalAlignment = VerticalAlignment.Center;
            slider.Tag = box;
            slider.Value = Math.Max(0, Math.Min(100, value));
            slider.ValueChanged += MaterialSlider_Changed;
            return slider;
        }

        private TextBox CreateNumberBox(
            double value,
            int min,
            int max,
            int step,
            RoutedEventHandler commit)
        {
            TextBox box = new TextBox();
            box.Width = 56;
            box.FontSize = 12.5;
            box.Text = ((int)Math.Round(value)).ToString();
            box.TextAlignment = TextAlignment.Right;
            box.VerticalAlignment = VerticalAlignment.Center;
            box.HorizontalAlignment = HorizontalAlignment.Left;
            ApplyNumberBoxStyle(box);
            box.Tag = new int[] { min, max, step };

            box.PreviewMouseWheel += delegate(object sender, MouseWheelEventArgs e)
            {
                int[] range = box.Tag as int[];
                if (range == null)
                {
                    return;
                }

                int current;
                if (!int.TryParse((box.Text ?? "").Trim(), out current))
                {
                    current = range[0];
                }

                int delta = e.Delta > 0 ? range[2] : -range[2];
                int next = Math.Max(range[0], Math.Min(range[1], current + delta));
                box.Text = next.ToString();
                if (commit != null)
                {
                    commit(box, new RoutedEventArgs());
                }

                e.Handled = true;
            };

            box.LostFocus += delegate
            {
                if (commit != null)
                {
                    commit(box, new RoutedEventArgs());
                }
            };

            box.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter)
                {
                    return;
                }

                if (commit != null)
                {
                    commit(box, new RoutedEventArgs());
                }

                e.Handled = true;
            };

            return box;
        }

        private static void ApplyNumberBoxStyle(TextBox box)
        {
            box.Background = Brushes.Transparent;
            box.BorderThickness = new Thickness(0);
            box.Foreground = GlassTheme.TextPrimaryBrush;
            box.CaretBrush = GlassTheme.CreateBrush(240, 140, 214, 255);
            box.SelectionBrush = GlassTheme.CreateBrush(90, 140, 214, 255);
            box.Padding = new Thickness(0);
            box.Height = 28;
            box.FontWeight = FontWeights.SemiBold;
            box.VerticalContentAlignment = VerticalAlignment.Center;
            box.FocusVisualStyle = null;

            ControlTemplate template = new ControlTemplate(typeof(TextBox));

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "BoxBorder";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            border.SetValue(Border.BackgroundProperty, GlassTheme.CreateBrush(18, 255, 255, 255));
            border.SetValue(Border.BorderBrushProperty, GlassTheme.CreateBrush(40, 255, 255, 255));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));

            FrameworkElementFactory host = new FrameworkElementFactory(typeof(ScrollViewer));
            host.Name = "PART_ContentHost";
            host.SetValue(FrameworkElement.MarginProperty, new Thickness(7, 0, 7, 0));
            host.SetValue(ScrollViewer.VerticalAlignmentProperty, VerticalAlignment.Center);
            host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            border.AppendChild(host);

            template.VisualTree = border;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(
                Border.BorderBrushProperty,
                GlassTheme.CreateBrush(96, 139, 226, 255),
                "BoxBorder"));
            template.Triggers.Add(hover);

            Trigger focused = new Trigger
            {
                Property = UIElement.IsKeyboardFocusWithinProperty,
                Value = true
            };
            focused.Setters.Add(new Setter(
                Border.BorderBrushProperty,
                GlassTheme.CreateBrush(190, 139, 226, 255),
                "BoxBorder"));
            focused.Setters.Add(new Setter(
                Border.BackgroundProperty,
                GlassTheme.CreateBrush(28, 112, 208, 255),
                "BoxBorder"));
            template.Triggers.Add(focused);

            box.Template = template;
        }

        private static Style GetSettingsSwitchStyle()
        {
            if (_settingsSwitchStyle != null)
            {
                return _settingsSwitchStyle;
            }

            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' " +
                "TargetType='{x:Type CheckBox}'>" +
                "<Setter Property='FocusVisualStyle' Value='{x:Null}'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type CheckBox}'>" +
                "<Border x:Name='Track' Width='44' Height='24' CornerRadius='12' " +
                "Background='#28FFFFFF' BorderBrush='#42FFFFFF' BorderThickness='1'>" +
                "<Border x:Name='Thumb' Width='16' Height='16' CornerRadius='8' " +
                "Background='#DCE6F5' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='3,0,3,0'/>" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='Track' Property='BorderBrush' Value='#78FFFFFF'/>" +
                "</Trigger>" +
                "<Trigger Property='IsChecked' Value='True'>" +
                "<Setter TargetName='Track' Property='Background' Value='#783AB2FF'/>" +
                "<Setter TargetName='Track' Property='BorderBrush' Value='#B88BE2FF'/>" +
                "<Setter TargetName='Thumb' Property='HorizontalAlignment' Value='Right'/>" +
                "<Setter TargetName='Thumb' Property='Background' Value='#FFFFFF'/>" +
                "</Trigger>" +
                "<Trigger Property='IsEnabled' Value='False'>" +
                "<Setter Property='Opacity' Value='0.42'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>";

            _settingsSwitchStyle = (Style)XamlReader.Parse(xaml);
            return _settingsSwitchStyle;
        }

        private static Style GetSettingsTextBoxStyle()
        {
            if (_settingsTextBoxStyle != null)
            {
                return _settingsTextBoxStyle;
            }

            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' " +
                "TargetType='{x:Type TextBox}'>" +
                "<Setter Property='FontFamily' Value='Microsoft YaHei UI'/>" +
                "<Setter Property='FontSize' Value='12'/>" +
                "<Setter Property='FocusVisualStyle' Value='{x:Null}'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type TextBox}'>" +
                "<Border x:Name='Border' CornerRadius='8' " +
                "Background='{TemplateBinding Background}' " +
                "BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1'>" +
                "<ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' " +
                "VerticalAlignment='Center'/>" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='Border' Property='BorderBrush' Value='#70FFFFFF'/>" +
                "</Trigger>" +
                "<Trigger Property='IsKeyboardFocusWithin' Value='True'>" +
                "<Setter TargetName='Border' Property='BorderBrush' Value='#A88BE2FF'/>" +
                "<Setter TargetName='Border' Property='Background' Value='#3A152235'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>";
            _settingsTextBoxStyle = (Style)XamlReader.Parse(xaml);
            return _settingsTextBoxStyle;
        }

        private static Style GetSettingsCheckBoxStyle()
        {
            if (_settingsCheckBoxStyle != null)
            {
                return _settingsCheckBoxStyle;
            }

            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' " +
                "TargetType='{x:Type CheckBox}'>" +
                "<Setter Property='Foreground' Value='#EEF4FF'/>" +
                "<Setter Property='FontFamily' Value='Microsoft YaHei UI'/>" +
                "<Setter Property='FontSize' Value='13'/>" +
                "<Setter Property='Cursor' Value='Hand'/>" +
                "<Setter Property='FocusVisualStyle' Value='{x:Null}'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type CheckBox}'>" +
                "<Grid Background='Transparent'>" +
                "<Grid.ColumnDefinitions>" +
                "<ColumnDefinition Width='17'/>" +
                "<ColumnDefinition Width='*'/>" +
                "</Grid.ColumnDefinitions>" +
                "<Border x:Name='Box' Width='17' Height='17' CornerRadius='4' " +
                "Background='#26060C15' BorderBrush='#52FFFFFF' BorderThickness='1'/>" +
                "<Path x:Name='CheckGlyph' Width='10' Height='8' Stretch='Fill' " +
                "Data='M 0,4 L 3.5,7 L 10,1' Stroke='#EAF8FF' StrokeThickness='1.7' " +
                "StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' " +
                "HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Collapsed'/>" +
                "<ContentPresenter Grid.Column='1' Margin='9,0,0,0' " +
                "VerticalAlignment='Center' RecognizesAccessKey='True'/>" +
                "</Grid>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='Box' Property='Background' Value='#3A223448'/>" +
                "<Setter TargetName='Box' Property='BorderBrush' Value='#78FFFFFF'/>" +
                "</Trigger>" +
                "<Trigger Property='IsChecked' Value='True'>" +
                "<Setter TargetName='Box' Property='Background' Value='#7A4BA7CF'/>" +
                "<Setter TargetName='Box' Property='BorderBrush' Value='#B08BE2FF'/>" +
                "<Setter TargetName='CheckGlyph' Property='Visibility' Value='Visible'/>" +
                "</Trigger>" +
                "<Trigger Property='IsEnabled' Value='False'>" +
                "<Setter Property='Opacity' Value='0.42'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>";

            _settingsCheckBoxStyle = (Style)XamlReader.Parse(xaml);
            return _settingsCheckBoxStyle;
        }

        private static Style GetSettingsRadioButtonStyle()
        {
            if (_settingsRadioButtonStyle != null)
            {
                return _settingsRadioButtonStyle;
            }

            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' " +
                "TargetType='{x:Type RadioButton}'>" +
                "<Setter Property='Foreground' Value='#EEF4FF'/>" +
                "<Setter Property='FontFamily' Value='Microsoft YaHei UI'/>" +
                "<Setter Property='FontSize' Value='13'/>" +
                "<Setter Property='Cursor' Value='Hand'/>" +
                "<Setter Property='FocusVisualStyle' Value='{x:Null}'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type RadioButton}'>" +
                "<Grid Background='Transparent'>" +
                "<Grid.ColumnDefinitions>" +
                "<ColumnDefinition Width='17'/>" +
                "<ColumnDefinition Width='*'/>" +
                "</Grid.ColumnDefinitions>" +
                "<Border x:Name='Ring' Width='17' Height='17' CornerRadius='8.5' " +
                "Background='#26060C15' BorderBrush='#52FFFFFF' BorderThickness='1'>" +
                "<Border x:Name='Dot' Width='7' Height='7' CornerRadius='3.5' " +
                "Background='#8BE2FF' HorizontalAlignment='Center' " +
                "VerticalAlignment='Center' Visibility='Collapsed'/>" +
                "</Border>" +
                "<ContentPresenter Grid.Column='1' Margin='9,0,0,0' " +
                "VerticalAlignment='Center' RecognizesAccessKey='True'/>" +
                "</Grid>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='Ring' Property='Background' Value='#3A223448'/>" +
                "<Setter TargetName='Ring' Property='BorderBrush' Value='#78FFFFFF'/>" +
                "</Trigger>" +
                "<Trigger Property='IsChecked' Value='True'>" +
                "<Setter TargetName='Ring' Property='BorderBrush' Value='#B08BE2FF'/>" +
                "<Setter TargetName='Dot' Property='Visibility' Value='Visible'/>" +
                "</Trigger>" +
                "<Trigger Property='IsEnabled' Value='False'>" +
                "<Setter Property='Opacity' Value='0.42'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>";

            _settingsRadioButtonStyle = (Style)XamlReader.Parse(xaml);
            return _settingsRadioButtonStyle;
        }

        private static Style GetSettingsSliderStyle()
        {
            if (_settingsSliderStyle != null)
            {
                return _settingsSliderStyle;
            }

            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' " +
                "TargetType='{x:Type Slider}'>" +
                "<Setter Property='Height' Value='26'/>" +
                "<Setter Property='FocusVisualStyle' Value='{x:Null}'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type Slider}'>" +
                "<Grid Margin='0,2'>" +
                "<Border Height='4' CornerRadius='2' Background='#32FFFFFF' " +
                "VerticalAlignment='Center'/>" +
                "<Track x:Name='PART_Track' VerticalAlignment='Center' " +
                "Minimum='{TemplateBinding Minimum}' Maximum='{TemplateBinding Maximum}' " +
                "Value='{TemplateBinding Value}' Orientation='Horizontal'>" +
                "<Track.DecreaseRepeatButton>" +
                "<RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>" +
                "<RepeatButton.Template>" +
                "<ControlTemplate TargetType='{x:Type RepeatButton}'>" +
                "<Border Height='4' CornerRadius='2' Background='#8BE2FF'/>" +
                "</ControlTemplate>" +
                "</RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.DecreaseRepeatButton>" +
                "<Track.IncreaseRepeatButton>" +
                "<RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>" +
                "<RepeatButton.Template>" +
                "<ControlTemplate TargetType='{x:Type RepeatButton}'>" +
                "<Border Height='4' Background='Transparent'/>" +
                "</ControlTemplate>" +
                "</RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.IncreaseRepeatButton>" +
                "<Track.Thumb>" +
                "<Thumb Width='16' Height='16' Cursor='Hand'>" +
                "<Thumb.Template>" +
                "<ControlTemplate TargetType='{x:Type Thumb}'>" +
                "<Grid>" +
                "<Ellipse x:Name='OuterRing' Fill='#152234' Stroke='#8BE2FF' StrokeThickness='2'/>" +
                "<Ellipse Width='6' Height='6' Fill='#EAF8FF'/>" +
                "</Grid>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='OuterRing' Property='Fill' Value='#243B57'/>" +
                "<Setter TargetName='OuterRing' Property='Stroke' Value='#B8EEFF'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Thumb.Template>" +
                "</Thumb>" +
                "</Track.Thumb>" +
                "</Track>" +
                "</Grid>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>";

            _settingsSliderStyle = (Style)XamlReader.Parse(xaml);
            return _settingsSliderStyle;
        }

        // =====================================================================
        // 业务逻辑事件处理
        // =====================================================================

        private void AddScheduledTask_Click(object sender, RoutedEventArgs e)
        {
            ScheduledTaskWindow dialog = new ScheduledTaskWindow();
            dialog.Owner = this;
            dialog.NonModal = true;
            dialog.Closed += delegate
            {
                if (!dialog.ResultAccepted || dialog.ResultTask == null)
                {
                    return;
                }

                if (_config.ScheduledTasks == null)
                {
                    _config.ScheduledTasks = new List<ScheduledTaskConfig>();
                }

                _config.ScheduledTasks.Add(dialog.ResultTask);
                ConfigStore.Save(_config);

                if (_scheduledTasks != null)
                {
                    _scheduledTasks.CheckNow();
                }

                RefreshSchedulePage();
            };
            dialog.Show();
        }

        private void EditScheduledTask_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            ScheduledTaskConfig task = button == null
                ? null
                : button.Tag as ScheduledTaskConfig;
            if (task == null || _config.ScheduledTasks == null)
            {
                return;
            }

            int index = _config.ScheduledTasks.IndexOf(task);
            if (index < 0)
            {
                return;
            }

            ScheduledTaskWindow dialog = new ScheduledTaskWindow(task);
            dialog.Owner = this;
            dialog.NonModal = true;
            dialog.Closed += delegate
            {
                if (!dialog.ResultAccepted || dialog.ResultTask == null)
                {
                    return;
                }

                if (_config.ScheduledTasks == null ||
                    index >= _config.ScheduledTasks.Count)
                {
                    return;
                }

                _config.ScheduledTasks[index] = dialog.ResultTask;
                ConfigStore.Save(_config);

                if (_scheduledTasks != null)
                {
                    _scheduledTasks.CheckNow();
                }

                RefreshSchedulePage();
            };
            dialog.Show();
        }

        private void ScheduleEnabled_Changed(object sender, RoutedEventArgs e)
        {
            CheckBox checkBox = sender as CheckBox;
            ScheduledTaskConfig task = checkBox == null
                ? null
                : checkBox.Tag as ScheduledTaskConfig;
            if (task == null)
            {
                return;
            }

            task.Enabled = checkBox.IsChecked == true;
            ConfigStore.Save(_config);

            if (_scheduledTasks != null)
            {
                _scheduledTasks.CheckNow();
            }

            RefreshSchedulePage();
        }

        private void RemoveScheduledTask_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            ScheduledTaskConfig task = button == null
                ? null
                : button.Tag as ScheduledTaskConfig;
            if (task == null || _config.ScheduledTasks == null)
            {
                return;
            }

            MessageBoxResult result = MessageBox.Show(
                "确定删除定时任务“" +
                (string.IsNullOrWhiteSpace(task.Name) ? "定时任务" : task.Name) +
                "”吗？",
                "GhostDesk",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes)
            {
                return;
            }

            _config.ScheduledTasks.Remove(task);
            ConfigStore.Save(_config);
            RefreshSchedulePage();
        }

        private static string GetTaskTypeLabel(string taskType)
        {
            if (string.Equals(taskType, ScheduledTaskConfig.TypeApplication, StringComparison.Ordinal))
            {
                return "应用";
            }
            if (string.Equals(taskType, ScheduledTaskConfig.TypeUrl, StringComparison.Ordinal))
            {
                return "网址";
            }
            if (string.Equals(taskType, ScheduledTaskConfig.TypeShutdown, StringComparison.Ordinal))
            {
                return "关机";
            }
            return "文件";
        }

        private static string DescribeSchedule(ScheduledTaskConfig task)
        {
            DateTime firstRun;
            string firstRunText = "";
            if (DateTime.TryParse(task.FirstRunUtc, out firstRun))
            {
                firstRunText = firstRun.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            }

            string description;
            if (string.Equals(task.ScheduleMode, ScheduledTaskConfig.ModeDaily, StringComparison.Ordinal))
            {
                description = "每天 " + (task.Time ?? "") +
                    (firstRunText.Length == 0 ? "" : " · 首次 " + firstRunText);
            }
            else if (string.Equals(task.ScheduleMode, ScheduledTaskConfig.ModeWeekly, StringComparison.Ordinal))
            {
                description = "每周" + GetWeekdayLabel(task.DayOfWeek) +
                    " " + (task.Time ?? "") +
                    (firstRunText.Length == 0 ? "" : " · 首次 " + firstRunText);
            }
            else if (string.Equals(task.ScheduleMode, ScheduledTaskConfig.ModeInterval, StringComparison.Ordinal))
            {
                description = "每隔 " + task.IntervalMinutes.ToString() +
                    " 分钟" +
                    (firstRunText.Length == 0 ? "" : " · 首次 " + firstRunText);
            }
            else
            {
                description = "一次性 · " +
                    (firstRunText.Length == 0 ? (task.Time ?? "") : firstRunText);
            }

            int countdown = ScheduledTaskRunner.GetEffectiveCountdownSeconds(task);
            if (countdown > 0)
            {
                description += " · 提前 " + countdown.ToString() + " 秒提醒";
            }
            else
            {
                description += " · 准点执行";
            }

            return description;
        }

        private static string GetWeekdayLabel(int dayOfWeek)
        {
            string[] names = new string[] { "日", "一", "二", "三", "四", "五", "六" };
            int index = Math.Max(0, Math.Min(names.Length - 1, dayOfWeek));
            return names[index];
        }

        private static string GetTaskTargetText(ScheduledTaskConfig task)
        {
            if (string.Equals(task.TaskType, ScheduledTaskConfig.TypeShutdown, StringComparison.Ordinal))
            {
                return "";
            }

            string target = (task.Target ?? "").Trim();
            if (target.Length == 0)
            {
                return "";
            }

            return "目标：" + target;
        }

        private void AddRegion_Click(object sender, RoutedEventArgs e)
        {
            double width = 360;
            double height = 180;
            double x = Math.Max(0.0, (SystemParameters.WorkArea.Width - width) / 2.0);
            double y = Math.Max(0.0, (SystemParameters.WorkArea.Height - height) / 2.0);

            RegionConfig region = new RegionConfig();
            region.Id = Guid.NewGuid().ToString("N");
            region.Name = "新分区";
            region.X = x;
            region.Y = y;
            region.Width = width;
            region.Height = height;
            region.ShowExtensions =
                _showExtensionsCheck != null && _showExtensionsCheck.IsChecked == true
                    ? "true"
                    : (AreAllRegionsShowingExtensions() ? "true" : "false");
            region.Items = new List<DesktopItem>();
            region.LaunchItems = new List<DesktopItem>();

            if (_config.Regions == null)
            {
                _config.Regions = new List<RegionConfig>();
            }
            _config.Regions.Add(region);
            if (_desktop != null)
            {
                _desktop.AddRegion(region);
            }
            RefreshRegionList();
            if (_showExtensionsCheck != null)
            {
                _showExtensionsCheck.IsEnabled = true;
            }
            ConfigStore.Save(_config);
        }

        private void ResetRegion_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            if (button == null)
            {
                return;
            }

            if (_desktop != null)
            {
                _desktop.ResetRegionPosition((string)button.Tag);
            }
            ConfigStore.Save(_config);
            RefreshRegionList();
        }

        private void RemoveRegion_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            if (button == null)
            {
                return;
            }

            string regionId = (string)button.Tag;
            if (_desktop != null)
            {
                _desktop.RemoveRegionById(regionId);
            }
            else if (_config.Regions != null)
            {
                _config.Regions.RemoveAll(delegate(RegionConfig r)
                {
                    return r != null && string.Equals(r.Id, regionId, StringComparison.Ordinal);
                });
            }

            ConfigStore.Save(_config);
            RefreshRegionList();
            if (_showExtensionsCheck != null)
            {
                _showExtensionsCheck.IsEnabled =
                    _config.Regions != null && _config.Regions.Count > 0;
            }
        }

        private void HideDelay_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_hideDelayValue == null)
            {
                return;
            }

            _config.IdleSeconds = Math.Round(e.NewValue, 1);
            _hideDelayValue.Text = _config.IdleSeconds.ToString("0.#") + " 秒";
            ConfigStore.Save(_config);
        }

        private void Fade_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_fadeValue == null)
            {
                return;
            }

            _config.FadeSeconds = Math.Round(e.NewValue, 1);
            _fadeValue.Text = _config.FadeSeconds.ToString("0.#") + " 秒";
            ConfigStore.Save(_config);
        }

        private static string FormatGroupHoverDelay(int delayMs)
        {
            return delayMs <= 0 ? "0 毫秒（立即）" : (delayMs.ToString() + " 毫秒");
        }

        private void GroupHoverDelay_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_groupHoverDelayValue == null)
            {
                return;
            }

            int delayMs = (int)Math.Round(e.NewValue / 20.0) * 20;
            if (delayMs < 0)
            {
                delayMs = 0;
            }
            else if (delayMs > 1500)
            {
                delayMs = 1500;
            }

            _config.GroupHoverOpenDelayMs = delayMs;
            _groupHoverDelayValue.Text = FormatGroupHoverDelay(delayMs);
            if (_desktop != null)
            {
                _desktop.ApplyGroupHoverOpenDelay();
            }
            ConfigStore.Save(_config);
        }

        private static string FormatPinHoldDelay(int delayMs)
        {
            return delayMs.ToString() + " 毫秒";
        }

        private void PinHoldDelay_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_pinHoldDelayValue == null)
            {
                return;
            }

            int delayMs = (int)Math.Round(e.NewValue / 50.0) * 50;
            if (delayMs < 100)
            {
                delayMs = 100;
            }
            else if (delayMs > 2000)
            {
                delayMs = 2000;
            }

            _config.CustomPinHoldDelayMs = delayMs;
            _pinHoldDelayValue.Text = FormatPinHoldDelay(delayMs);
            if (_desktop != null)
            {
                _desktop.ApplyCustomPinHoldDelay();
            }
            ConfigStore.Save(_config);
        }

        private void AutoStart_Changed(object sender, RoutedEventArgs e)
        {
            if (_autoStartCheck == null)
            {
                return;
            }

            _config.AutoStart = _autoStartCheck.IsChecked == true;
            if (_setAutoStart != null)
            {
                _setAutoStart(_config.AutoStart);
            }
        }

        private void ShowHiddenFiles_Changed(object sender, RoutedEventArgs e)
        {
            if (_showHiddenFilesCheck == null || _suppressVisibilityChange)
            {
                return;
            }

            bool previous = _config.ShowHiddenFiles;
            bool desired = _showHiddenFilesCheck.IsChecked == true;
            if (desired == previous)
            {
                return;
            }

            if (desired)
            {
                if (!_config.ExplorerHiddenOriginal.HasValue)
                {
                    _config.ExplorerHiddenOriginal = StorageSafety.ReadExplorerHidden();
                }

                if (StorageSafety.SetExplorerHidden(1))
                {
                    _config.ShowHiddenFiles = true;
                    ConfigStore.Save(_config);
                    return;
                }
            }
            else
            {
                int original = 2;
                if (_config.ExplorerHiddenOriginal.HasValue &&
                    _config.ExplorerHiddenOriginal.Value != 0)
                {
                    original = _config.ExplorerHiddenOriginal.Value;
                }

                if (StorageSafety.SetExplorerHidden(original))
                {
                    ItemStorage.SynchronizeManagedVisibility(_config, false);
                    _config.ShowHiddenFiles = false;
                    _config.ExplorerHiddenOriginal = null;
                    ConfigStore.Save(_config);
                    return;
                }
            }

            _suppressVisibilityChange = true;
            try
            {
                _showHiddenFilesCheck.IsChecked = previous;
            }
            finally
            {
                _suppressVisibilityChange = false;
            }

            MessageBox.Show(
                "无法修改资源管理器「显示隐藏文件」设置，请稍后重试。",
                "GhostDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        private void BackupInterval_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_backupIntervalValue == null)
            {
                return;
            }

            _config.BackupIntervalHours = Math.Round(e.NewValue, 0);
            _backupIntervalValue.Text = ((int)e.NewValue).ToString() + " 小时";
            ConfigStore.Save(_config);
        }

        private void BackupCount_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_backupCountValue == null)
            {
                return;
            }

            _config.BackupMaxCount = (int)Math.Round(e.NewValue, 0);
            _backupCountValue.Text = ((int)e.NewValue).ToString() + " 份";
            ConfigStore.Save(_config);
        }

        private void EdgeDockBand_Changed(object sender, RoutedEventArgs e)
        {
            SyncSliderFromBox(_edgeDockBandSlider, _edgeDockBandBox, 0, 240);
            ApplyDockValuesFromControls();
        }

        private void ResetDockSettings_Click(object sender, RoutedEventArgs e)
        {
            _config.EdgeDockBand = AppConfig.DefaultEdgeDockBand;
            _config.SafeInsetTop = 0;
            _config.SafeInsetBottom = 0;
            _config.SafeInsetLeft = 0;
            _config.SafeInsetRight = 0;

            _dockSyncBusy = true;
            try
            {
                if (_edgeDockBandSlider != null) _edgeDockBandSlider.Value = AppConfig.DefaultEdgeDockBand;
                if (_edgeDockBandBox != null) _edgeDockBandBox.Text = AppConfig.DefaultEdgeDockBand.ToString();
                if (_safeTopSlider != null) _safeTopSlider.Value = 0;
                if (_safeTopBox != null) _safeTopBox.Text = "0";
                if (_safeBottomSlider != null) _safeBottomSlider.Value = 0;
                if (_safeBottomBox != null) _safeBottomBox.Text = "0";
                if (_safeSideSlider != null) _safeSideSlider.Value = 0;
                if (_safeSideBox != null) _safeSideBox.Text = "0";
            }
            finally
            {
                _dockSyncBusy = false;
            }

            ConfigStore.Save(_config);
            if (_desktop != null)
            {
                _desktop.ApplyDockSettings();
            }
        }

        private void SafeInset_Changed(object sender, RoutedEventArgs e)
        {
            SyncSliderFromBox(_safeTopSlider, _safeTopBox, 0, 400);
            SyncSliderFromBox(_safeBottomSlider, _safeBottomBox, 0, 400);
            SyncSliderFromBox(_safeSideSlider, _safeSideBox, 0, 400);
            ApplyDockValuesFromControls();
        }

        private void DockSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_dockSyncBusy)
            {
                return;
            }

            Slider slider = sender as Slider;
            if (slider == null)
            {
                return;
            }

            _dockSyncBusy = true;
            try
            {
                int value = (int)Math.Round(e.NewValue);
                TextBox box = slider.Tag as TextBox;
                if (box != null)
                {
                    string text = value.ToString();
                    if (!string.Equals(box.Text, text, StringComparison.Ordinal))
                    {
                        box.Text = text;
                    }
                }

                ApplyDockValuesFromControls();
            }
            finally
            {
                _dockSyncBusy = false;
            }
        }

        private void SyncSliderFromBox(Slider slider, TextBox box, int min, int max)
        {
            if (slider == null || box == null)
            {
                return;
            }

            int value = ParseDockValue(box, min, max);
            if (Math.Abs(slider.Value - value) <= 0.01)
            {
                return;
            }

            _dockSyncBusy = true;
            try
            {
                slider.Value = value;
            }
            finally
            {
                _dockSyncBusy = false;
            }
        }

        private static bool TryParseNumberBox(TextBox box, int min, int max, out int value)
        {
            value = min;
            if (box == null)
            {
                return false;
            }

            int parsed;
            if (!int.TryParse((box.Text ?? "").Trim(), out parsed))
            {
                return false;
            }

            value = Math.Max(min, Math.Min(max, parsed));
            return true;
        }

        private static int ParseDockValue(TextBox box, int min, int max)
        {
            int value;
            if (!int.TryParse((box.Text ?? "").Trim(), out value))
            {
                value = min;
            }

            return Math.Max(min, Math.Min(max, value));
        }

        private void ApplyDockValuesFromControls()
        {
            if (_edgeDockBandBox == null ||
                _safeTopBox == null ||
                _safeBottomBox == null ||
                _safeSideBox == null)
            {
                return;
            }

            int band = ParseDockValue(_edgeDockBandBox, 0, 240);
            int top = ParseDockValue(_safeTopBox, 0, 400);
            int bottom = ParseDockValue(_safeBottomBox, 0, 400);
            int side = ParseDockValue(_safeSideBox, 0, 400);
            _config.EdgeDockBand = band;
            _config.SafeInsetTop = top;
            _config.SafeInsetBottom = bottom;
            _config.SafeInsetLeft = side;
            _config.SafeInsetRight = side;
            ApplyDockSettings();
        }

        private void ApplyDockSettings()
        {
            ConfigStore.Save(_config);
            if (_desktop != null)
            {
                _desktop.ApplyDockSettings();
            }
        }

        private void MaterialSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_matSyncBusy)
            {
                return;
            }

            Slider slider = sender as Slider;
            if (slider == null)
            {
                return;
            }

            _matSyncBusy = true;
            try
            {
                int value = (int)Math.Round(e.NewValue);
                TextBox box = slider.Tag as TextBox;
                if (box != null)
                {
                    string text = value.ToString();
                    if (!string.Equals(box.Text, text, StringComparison.Ordinal))
                    {
                        box.Text = text;
                    }
                }

                ApplyMaterialValues();
            }
            finally
            {
                _matSyncBusy = false;
            }
        }

        private void Material_Changed(object sender, RoutedEventArgs e)
        {
            // 修复原缺失的 _matOpacitySlider 反向同步
            SyncMaterialSlider(_matOpacitySlider, _matOpacityBox);
            SyncMaterialSlider(_matTintSlider, _matTintBox);
            SyncMaterialSlider(_matBorderSlider, _matBorderBox);
            SyncMaterialSlider(_matShadowSlider, _matShadowBox);
            ApplyMaterialValues();
        }

        private void SyncMaterialSlider(Slider slider, TextBox box)
        {
            if (slider == null || box == null)
            {
                return;
            }

            int value = ParseDockValue(box, 0, 100);
            if (Math.Abs(slider.Value - value) <= 0.01)
            {
                return;
            }

            _matSyncBusy = true;
            try
            {
                slider.Value = value;
            }
            finally
            {
                _matSyncBusy = false;
            }
        }

        private void ApplyMaterialValues()
        {
            if (_matOpacityBox == null ||
                _matTintBox == null ||
                _matBorderBox == null ||
                _matShadowBox == null)
            {
                return;
            }

            int opacity;
            int tint;
            int border;
            int shadow;
            if (!TryParseNumberBox(_matOpacityBox, 0, 100, out opacity) ||
                !TryParseNumberBox(_matTintBox, 0, 100, out tint) ||
                !TryParseNumberBox(_matBorderBox, 0, 100, out border) ||
                !TryParseNumberBox(_matShadowBox, 0, 100, out shadow))
            {
                return;
            }

            _config.MaterialOpacity = opacity;
            _config.MaterialTint = tint;
            _config.MaterialBorder = border;
            _config.MaterialShadow = shadow;
            UpdateMaterialLivePreview();
            ConfigStore.Save(_config);
            if (_desktop != null)
            {
                _desktop.ApplyMaterialSettings();
            }
        }

        private void EnableGuides_Changed(object sender, RoutedEventArgs e)
        {
            if (_enableGuidesCheck == null)
            {
                return;
            }

            _config.EnableGuides = _enableGuidesCheck.IsChecked == true;
            ConfigStore.Save(_config);
        }

        private void EnableSnap_Changed(object sender, RoutedEventArgs e)
        {
            if (_enableSnapCheck == null)
            {
                return;
            }

            _config.EnableSnap = _enableSnapCheck.IsChecked == true;
            ConfigStore.Save(_config);
        }

        private void CollapseHover_Changed(object sender, RoutedEventArgs e)
        {
            if (_collapseHoverButtonRadio == null || _collapseHoverRowRadio == null)
            {
                return;
            }

            _config.CollapseHoverTrigger =
                _collapseHoverRowRadio.IsChecked == true
                    ? AppConfig.CollapseHoverRow
                    : AppConfig.CollapseHoverButton;
            UpdateCollapseOptionCardVisuals();
            if (_desktop != null)
            {
                _desktop.ApplyCollapseHoverTrigger();
            }
            ConfigStore.Save(_config);
        }

        private bool AreAllRegionsShowingExtensions()
        {
            if (_config.Regions == null || _config.Regions.Count == 0)
            {
                return true;
            }

            foreach (RegionConfig region in _config.Regions)
            {
                if (region != null &&
                    string.Equals(region.ShowExtensions, "false", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }

        private void ShowExtensions_Changed(object sender, RoutedEventArgs e)
        {
            if (_showExtensionsCheck == null || _config.Regions == null)
            {
                return;
            }

            bool show = _showExtensionsCheck.IsChecked == true;
            string value = show ? "true" : "false";
            foreach (RegionConfig region in _config.Regions)
            {
                if (region != null)
                {
                    region.ShowExtensions = value;
                }
            }

            if (_desktop != null)
            {
                _desktop.RefreshRegionItems();
            }
            ConfigStore.Save(_config);
        }

        private void ReloadApplication_Click(object sender, RoutedEventArgs e)
        {
            if (_reloadApplication != null)
            {
                ConfigStore.Save(_config);
                RestoreExplorerHiddenBeforeRestart();
                _reloadApplication();
            }
        }

        private void OpenGitHub_Click(object sender, RoutedEventArgs e)
        {
            OpenUrl("https://github.com/" + AppInfo.GitHubOwner + "/" + AppInfo.GitHubRepo);
        }

        private void OpenRelease_Click(object sender, RoutedEventArgs e)
        {
            OpenUrl(AppInfo.ReleasesUrl);
        }

        private void CheckForUpdates_Click(object sender, RoutedEventArgs e)
        {
            if (_checkForUpdates != null)
            {
                _checkForUpdates();
            }
        }

        private void Contact_Click(object sender, RoutedEventArgs e)
        {
            ContactWindow.ShowContact();
        }

        private void Donate_Click(object sender, RoutedEventArgs e)
        {
            DonateWindow.ShowDonate();
        }

        private static void OpenUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }

            try
            {
                Process.Start(url);
            }
            catch
            {
            }
        }

        private static Geometry CreateNotesIcon()
        {
            try
            {
                return Geometry.Parse(NotesIconPath);
            }
            catch
            {
                return null;
            }
        }

        private void ShowUsageGuide()
        {
            List<string> sections = new List<string>();
            sections.Add("【自定义图标位置与自动排序】");
            sections.Add("• 自动排序：正常快速拖动图标可交换或调整顺序，其余未固定图标会自动顺排。");
            sections.Add("• 拖动停留固定：在自动排序模式下，拖住图标到空白网格停留片刻出现「松手固定」蓝框后松手，即可将图标严格对齐网格固定到当前位置（在顺排格内停留仅调整顺序、不触发固定；可在「隐身与交互」中调节停留触发延迟）。");
            sections.Add("• 固定摆放与整理：已固定图标右上角带青蓝角标点，可随拖随放；右键单个图标可「固定 / 取消固定位置」，右键分区 →「图标排列」可切换固定摆放（切回自动排序会按当前顺序解除全部固定）或一键整理。");

            sections.Add("【分区内图标二次分类分组】");
            sections.Add("• 拖拽合并：将图标拖到另一图标或分组中心高亮处松手，即可合并成四宫格分组方格（也可右键新建或移入分组）。");
            sections.Add("• 悬停展开与拖出：鼠标悬停或点击分组可在原地展开玻璃弹窗（悬停延迟可在「隐身与交互」调节），鼠标移开即刻收起；拖出弹窗外可还原到分区，仅剩 1 项时自动拆组为普通图标。");
            sections.Add("• 移动与改名：展开后按住弹窗顶部标题栏可直接拖动移动整个分组方格；单击标题或 ✎ 按钮即可原地重命名。");

            sections.Add("【分区贴边、材质与隐身】");
            sections.Add("• 双击分区标题可重命名；拖到屏幕四边可自动贴靠收起，右键分区可自定义独立材质或固定贴边方向。");
            sections.Add("• 双击右下角托盘图标可随时切换「常驻显示」与「自动隐身」模式。");

            sections.Add("【一键启动与定时任务】");
            sections.Add("• 右键图标 →「加入一键启动」后，可点分区标题栏闪电按钮按设定间隔集中启动；「定时启动」支持一次性、每日、每周及间隔任务。");
            sections.Add("• 文件收纳与防误删安全机制详情，请查看「关于软件 → 收纳安全说明」。");

            InfoWindow window = new InfoWindow(
                "GhostDesk 使用说明",
                "常用手势、二次分组与快捷操作汇总（按 Esc 或点击「知道了」关闭）",
                sections);
            window.Owner = this;
            window.ShowDialog();
        }

        private void ShowNotes()
        {
            List<string> sections = new List<string>();
            sections.Add("• 桌面上的项目：拖入分区后仅在原地添加「隐藏」属性，原始文件位置与内容不变。");
            sections.Add("• 桌面以外的路径：在原目录生成同名 .lnk 快捷方式，分区仅引用该快捷方式，源文件毫发无损。");
            sections.Add("• 放回桌面 / 放回源路径：仅移除分区引用并恢复桌面可见性，不搬动原始文件。");
            sections.Add("• 删除（回收站）：对桌面项目移入系统回收站；对桌面外项目仅删除代建的快捷方式或移除分区记录，绝不删桌面外源文件。");
            sections.Add("• 临时显示隐藏文件：仅切换资源管理器的「显示隐藏的项目」开关，关闭或退出程序时自动还原。");
            InfoWindow window = new InfoWindow(
                "分区收纳安全说明",
                "小彩蛋：双击已固定应用区或托盘的 GhostDesk 图标可切换常驻显示。",
                sections);
            window.Owner = this;
            window.ShowDialog();
        }

        private void Done_Click(object sender, RoutedEventArgs e)
        {
            ConfigStore.Save(_config);
            Close();
        }
    }
}
