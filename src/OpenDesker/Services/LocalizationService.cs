using System;
using System.Collections.Generic;

namespace OpenDesker.Services;

/// <summary>
/// Bilingual localization helper (zh-CN / en-US) with live language change notification.
/// </summary>
public sealed class LocalizationService
{
    public static LocalizationService Instance { get; } = new();

    private string _currentLanguage = "zh-CN";

    public event Action? LanguageChanged;

    public string CurrentLanguage
    {
        get => _currentLanguage;
        set
        {
            string normalized = value.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en-US" : "zh-CN";
            if (_currentLanguage != normalized)
            {
                _currentLanguage = normalized;
                LanguageChanged?.Invoke();
            }
        }
    }

    public string Get(string key)
    {
        var dict = _currentLanguage == "en-US" ? EnStrings : ZhStrings;
        if (dict.TryGetValue(key, out var val)) return val;
        if (EnStrings.TryGetValue(key, out var fallback)) return fallback;
        return key;
    }

    public string this[string key] => Get(key);

    private static readonly Dictionary<string, string> ZhStrings = new()
    {
        ["AppName"] = "可莉桌面盒子",
        ["NewBox"] = "新建盒子",
        ["NewFolderPortal"] = "新建文件夹映射",
        ["ShowAllBoxes"] = "显示全部盒子",
        ["HideAllBoxes"] = "隐藏全部盒子",
        ["AutoOrganize"] = "一键整理桌面",
        ["QuickSearch"] = "快捷搜索 (Alt+Space)",
        ["ToggleNativeIcons"] = "显示原生桌面图标",
        ["Settings"] = "设置中心...",
        ["BackupLayout"] = "导出布局快照...",
        ["RestoreLayout"] = "导入布局快照...",
        ["Exit"] = "退出 可莉桌面盒子",

        ["RenameBox"] = "重命名盒子",
        ["SortBy"] = "排序方式",
        ["SortCustom"] = "自定义排序",
        ["SortNameAsc"] = "按名称升序",
        ["SortNameDesc"] = "按名称降序",
        ["SortModifiedDesc"] = "按修改时间",
        ["SortTypeAsc"] = "按类型",
        ["IconSize"] = "图标大小",
        ["IconSmall"] = "小图标 (32px)",
        ["IconMedium"] = "中图标 (48px)",
        ["IconLarge"] = "大图标 (64px)",
        ["AutoRollup"] = "自动卷起",
        ["LockBox"] = "锁定位置与大小",
        ["BoxAppearance"] = "盒子外观设置...",
        ["ApplySizeToAll"] = "将此盒尺寸应用到全部盒子",
        ["OpenFolderInExplorer"] = "在资源管理器中打开",
        ["ChangePortalFolder"] = "更换映射文件夹...",
        ["RefreshPortal"] = "刷新",
        ["DeleteBox"] = "删除盒子",
        ["DeleteBoxConfirm"] = "确定要删除盒子“{0}”吗？（不会删除磁盘上的实际文件）",

        ["Open"] = "打开",
        ["OpenAsAdmin"] = "以管理员身份运行",
        ["OpenFileLocation"] = "打开文件所在位置",
        ["RenameItem"] = "重命名",
        ["CopyPath"] = "复制路径",
        ["RemoveFromBox"] = "从盒子移除",
        ["DeleteToRecycleBin"] = "删除到回收站",
        ["Properties"] = "属性",
        ["DeleteFileConfirm"] = "确定要将“{0}”移入回收站吗？",

        ["NewBoxTitlePrompt"] = "请输入新盒子名称：",
        ["RenameBoxPrompt"] = "请输入新的盒子名称：",
        ["RenameItemPrompt"] = "请输入新文件名：",
        ["DefaultNewBoxName"] = "桌面盒子",
        ["SelectPortalFolder"] = "选择要映射到桌面的文件夹",
        ["EmptyBoxHint"] = "拖拽文件或快捷方式到此处",
        ["ParentFolder"] = "返回上级",

        ["SettingsTitle"] = "可莉桌面盒子 · 桌面美学与设置",
        ["TabGeneral"] = "桌面交互",
        ["TabAppearance"] = "沉浸外观",
        ["TabRules"] = "自动整理",
        ["TabBackup"] = "布局快照",
        ["TabAbout"] = "关于开源",

        ["LanguageLabel"] = "界面语言",
        ["AutoStartLabel"] = "开机自动启动",
        ["HideNativeIconsLabel"] = "隐藏 Windows 原生桌面图标（退出时自动恢复）",
        ["DoubleClickToggleLabel"] = "双击桌面空白处快速隐藏 / 显示全部盒子",
        ["AutoRouteLabel"] = "自动将桌面新增文件归类到对应盒子",
        ["ToggleHotkeyLabel"] = "显示/隐藏快捷键",
        ["SearchHotkeyLabel"] = "快捷搜索快捷键",
        ["ConfigPathLabel"] = "当前配置文件位置：",

        ["ThemePresetLabel"] = "沉浸风格预设",
        ["PresetSeamlessGlass"] = "极简通透",
        ["PresetSeamlessGlassDesc"] = "低存在感磨砂玻璃，悬停显现操作",
        ["PresetBorderlessZen"] = "无界禅意",
        ["PresetBorderlessZenDesc"] = "静置无框融入壁纸，悬停浮现玻璃",
        ["PresetObsidianAcrylic"] = "暗夜琉璃",
        ["PresetObsidianAcrylicDesc"] = "深邃质感玻璃，适合明亮或多彩壁纸",
        ["PresetFrostedMist"] = "霜白轻雾",
        ["PresetFrostedMistDesc"] = "柔和浅色磨砂，适配浅色极简壁纸",
        ["MatchWallpaper"] = "随壁纸智能取色",
        ["MatchWallpaperFailed"] = "未能读取当前桌面壁纸文件，已保留当前配色。",
        ["BgColorLabel"] = "盒子底色",
        ["TitleColorLabel"] = "顶部栏颜色",
        ["TitleBarOpacityLabel"] = "顶部栏透明度",
        ["TextColorLabel"] = "文字颜色",
        ["BorderColorLabel"] = "边框颜色",
        ["BorderThicknessLabel"] = "边框粗细",
        ["BorderOpacityLabel"] = "边框透明度",
        ["TitleAlignLabel"] = "标题对齐",
        ["AlignLeft"] = "居左",
        ["AlignCenter"] = "居中",
        ["AlignRight"] = "居右",
        ["TitleVisibilityLabel"] = "标题显示",
        ["TitleFontSizeLabel"] = "标题字号",
        ["TitleAlways"] = "始终显示",
        ["TitleOnHover"] = "仅悬停",
        ["TitleHidden"] = "隐藏文字",
        ["ShowItemLabelsLabel"] = "显示图标名称文字（关闭后仅显示纯图标）",
        ["ItemSpacingLabel"] = "图标间距",
        ["ContentPaddingLabel"] = "盒内边距",
        ["LivePreviewTitle"] = "实时桌面效果预览",
        ["PreviewIdleMode"] = "静置状态",
        ["PreviewHoverMode"] = "悬停状态",
        ["SectionColors"] = "色彩与顶栏",
        ["SectionEdges"] = "边缘与形体",
        ["SectionTypography"] = "标题与文字",
        ["SectionEffects"] = "交互与细节",
        ["OpacityLabel"] = "静置与悬停透明度",
        ["IdleOpacityLabel"] = "静置透明度",
        ["HoverOpacityLabel"] = "悬停透明度",
        ["CornerRadiusLabel"] = "盒子圆角",
        ["EnableBlurLabel"] = "启用 Windows 磨砂背景模糊",
        ["BorderlessZenLabel"] = "无界禅意模式（静置时隐藏边框与底色）",
        ["HideControlsHoverLabel"] = "静置隐藏标题按钮，鼠标悬停时优雅浮现",
        ["EnableHoverEffectLabel"] = "启用盒子悬停高亮与图标上浮效果",
        ["ApplyToAllBoxes"] = "应用到全部盒子",
        ["HeaderSeparatorLabel"] = "显示标题栏细微分隔线",
        ["ShowItemCountLabel"] = "标题旁显示项目数量",
        ["TitleCenteredLabel"] = "标题居中对齐",
        ["TextShadowLabel"] = "为图标文字添加轻微阴影（提升壁纸对比度）",
        ["SmoothAnimLabel"] = "启用平滑过渡动画",
        ["DefaultIconSizeLabel"] = "默认图标尺寸",
        ["ShowExtLabel"] = "显示文件扩展名",
        ["SnapGridLabel"] = "拖拽时轻柔磁吸屏幕边缘与相邻盒子",
        ["Revert"] = "撤销更改",
        ["Done"] = "完成",

        ["RulesHint"] = "一键整理或桌面新增文件时，将按优先级自上而下匹配规则：",
        ["AddRule"] = "添加规则",
        ["DeleteRule"] = "删除选中规则",
        ["RunAutoOrganizeNow"] = "立即一键整理桌面",
        ["AutoOrganizeDone"] = "桌面整理完成！共整理了 {0} 个项目到 {1} 个盒子中。",

        ["BackupHint"] = "可将当前所有盒子的位置、大小、外观和分类规则导出为 JSON 快照，随时恢复。",
        ["ExportSnapshot"] = "导出布局快照 (.json)",
        ["ImportSnapshot"] = "导入布局快照 (.json)",
        ["ResetDefaultLayout"] = "重置为默认布局",
        ["ExportSuccess"] = "布局快照已成功导出。",
        ["ImportSuccess"] = "布局快照已成功导入并应用。",
        ["ResetConfirm"] = "确定要重置所有盒子为默认布局吗？",

        ["AboutDesc"] = "可莉桌面盒子 (KleeDesker) 是一款受 Coodesker 1.0 启发的免费、轻量、开源的 Windows 桌面整理工具。\n采用 MIT 开源协议，永久免费、无广告、无联网遥测。",
        ["Save"] = "保存并应用",
        ["Cancel"] = "取消",
        ["OK"] = "确定",
        ["QuickSearchPlaceholder"] = "搜索桌面文件、快捷方式或映射文件夹中的项目...",
        ["QuickSearchHint"] = "↑↓ 选择 · Enter 打开 · Ctrl+Enter 打开所在位置 · Esc 关闭"
    };

    private static readonly Dictionary<string, string> EnStrings = new()
    {
        ["AppName"] = "KleeDesker",
        ["NewBox"] = "New Box",
        ["NewFolderPortal"] = "New Folder Portal",
        ["ShowAllBoxes"] = "Show All Boxes",
        ["HideAllBoxes"] = "Hide All Boxes",
        ["AutoOrganize"] = "Auto-Organize Desktop",
        ["QuickSearch"] = "Quick Search (Alt+Space)",
        ["ToggleNativeIcons"] = "Show Native Desktop Icons",
        ["Settings"] = "Settings...",
        ["BackupLayout"] = "Export Layout Snapshot...",
        ["RestoreLayout"] = "Import Layout Snapshot...",
        ["Exit"] = "Exit KleeDesker",

        ["RenameBox"] = "Rename Box",
        ["SortBy"] = "Sort By",
        ["SortCustom"] = "Custom Order",
        ["SortNameAsc"] = "Name (A-Z)",
        ["SortNameDesc"] = "Name (Z-A)",
        ["SortModifiedDesc"] = "Date Modified",
        ["SortTypeAsc"] = "File Type",
        ["IconSize"] = "Icon Size",
        ["IconSmall"] = "Small (32px)",
        ["IconMedium"] = "Medium (48px)",
        ["IconLarge"] = "Large (64px)",
        ["AutoRollup"] = "Auto-Rollup",
        ["LockBox"] = "Lock Position & Size",
        ["BoxAppearance"] = "Box Appearance...",
        ["ApplySizeToAll"] = "Apply Box Size to All",
        ["OpenFolderInExplorer"] = "Open in Explorer",
        ["ChangePortalFolder"] = "Change Mapped Folder...",
        ["RefreshPortal"] = "Refresh",
        ["DeleteBox"] = "Delete Box",
        ["DeleteBoxConfirm"] = "Delete box \"{0}\"? (Files on disk will NOT be deleted)",

        ["Open"] = "Open",
        ["OpenAsAdmin"] = "Run as Administrator",
        ["OpenFileLocation"] = "Open File Location",
        ["RenameItem"] = "Rename",
        ["CopyPath"] = "Copy Path",
        ["RemoveFromBox"] = "Remove from Box",
        ["DeleteToRecycleBin"] = "Move to Recycle Bin",
        ["Properties"] = "Properties",
        ["DeleteFileConfirm"] = "Move \"{0}\" to the Recycle Bin?",

        ["NewBoxTitlePrompt"] = "Enter new box name:",
        ["RenameBoxPrompt"] = "Enter new box name:",
        ["RenameItemPrompt"] = "Enter new file name:",
        ["DefaultNewBoxName"] = "Desktop Box",
        ["SelectPortalFolder"] = "Select a folder to map onto the desktop",
        ["EmptyBoxHint"] = "Drag files or shortcuts here",
        ["ParentFolder"] = "Up",

        ["SettingsTitle"] = "KleeDesker Studio",
        ["TabGeneral"] = "Behavior",
        ["TabAppearance"] = "Appearance",
        ["TabRules"] = "Auto-Organize",
        ["TabBackup"] = "Snapshots",
        ["TabAbout"] = "About",

        ["LanguageLabel"] = "Language",
        ["AutoStartLabel"] = "Start automatically with Windows",
        ["HideNativeIconsLabel"] = "Hide native Windows desktop icons (auto-restored on exit)",
        ["DoubleClickToggleLabel"] = "Double-click empty desktop to hide / show all boxes",
        ["AutoRouteLabel"] = "Automatically route new desktop files using rules",
        ["ToggleHotkeyLabel"] = "Show/Hide Hotkey",
        ["SearchHotkeyLabel"] = "Quick Search Hotkey",
        ["ConfigPathLabel"] = "Config file location:",

        ["ThemePresetLabel"] = "Immersive Theme Presets",
        ["PresetSeamlessGlass"] = "Seamless Glass",
        ["PresetSeamlessGlassDesc"] = "Low-profile frosted glass, controls reveal on hover",
        ["PresetBorderlessZen"] = "Borderless Zen",
        ["PresetBorderlessZenDesc"] = "Floating icons on wallpaper when idle, glass on hover",
        ["PresetObsidianAcrylic"] = "Obsidian Acrylic",
        ["PresetObsidianAcrylicDesc"] = "Deep tinted glass for bright or vivid wallpapers",
        ["PresetFrostedMist"] = "Frosted Mist",
        ["PresetFrostedMistDesc"] = "Soft bright frosted mist for light wallpapers",
        ["MatchWallpaper"] = "Match Wallpaper",
        ["MatchWallpaperFailed"] = "Could not read active desktop wallpaper.",
        ["BgColorLabel"] = "Box Tint",
        ["TitleColorLabel"] = "Top Bar Color",
        ["TitleBarOpacityLabel"] = "Top Bar Opacity",
        ["TextColorLabel"] = "Text Color",
        ["BorderColorLabel"] = "Border Color",
        ["BorderThicknessLabel"] = "Border Width",
        ["BorderOpacityLabel"] = "Border Opacity",
        ["TitleAlignLabel"] = "Title Align",
        ["AlignLeft"] = "Left",
        ["AlignCenter"] = "Center",
        ["AlignRight"] = "Right",
        ["TitleVisibilityLabel"] = "Title Text",
        ["TitleFontSizeLabel"] = "Title Size",
        ["TitleAlways"] = "Always",
        ["TitleOnHover"] = "On Hover",
        ["TitleHidden"] = "Hidden",
        ["ShowItemLabelsLabel"] = "Show icon labels (hide for pure icon look)",
        ["ItemSpacingLabel"] = "Icon Spacing",
        ["ContentPaddingLabel"] = "Inner Padding",
        ["LivePreviewTitle"] = "Live Desktop Preview",
        ["PreviewIdleMode"] = "Idle",
        ["PreviewHoverMode"] = "Hover",
        ["SectionColors"] = "Colors & Top Bar",
        ["SectionEdges"] = "Edges & Shape",
        ["SectionTypography"] = "Title & Labels",
        ["SectionEffects"] = "Effects & Feel",
        ["OpacityLabel"] = "Idle & Hover Opacity",
        ["IdleOpacityLabel"] = "Idle Opacity",
        ["HoverOpacityLabel"] = "Hover Opacity",
        ["CornerRadiusLabel"] = "Corner Radius",
        ["EnableBlurLabel"] = "Enable Windows Blur Backdrop",
        ["BorderlessZenLabel"] = "Borderless Zen (hide frame & tint when idle)",
        ["HideControlsHoverLabel"] = "Hide header buttons until hover",
        ["EnableHoverEffectLabel"] = "Enable box hover highlight & icon lift",
        ["ApplyToAllBoxes"] = "Apply to All",
        ["HeaderSeparatorLabel"] = "Show subtle header separator line",
        ["ShowItemCountLabel"] = "Show item count beside title",
        ["TitleCenteredLabel"] = "Center-align box title",
        ["TextShadowLabel"] = "Soft text shadow for wallpaper legibility",
        ["SmoothAnimLabel"] = "Enable smooth transitions",
        ["DefaultIconSizeLabel"] = "Default Icon Size",
        ["ShowExtLabel"] = "Show file extensions",
        ["SnapGridLabel"] = "Magnetic edge & sibling alignment",
        ["Revert"] = "Revert",
        ["Done"] = "Done",

        ["RulesHint"] = "Rules are evaluated top-to-bottom by priority during auto-organize and file drop:",
        ["AddRule"] = "Add Rule",
        ["DeleteRule"] = "Delete Selected Rule",
        ["RunAutoOrganizeNow"] = "Run Auto-Organize Desktop Now",
        ["AutoOrganizeDone"] = "Organized {0} items into {1} boxes!",

        ["BackupHint"] = "Export or import all box positions, sizes, styles, and classification rules as a JSON snapshot.",
        ["ExportSnapshot"] = "Export Layout Snapshot (.json)",
        ["ImportSnapshot"] = "Import Layout Snapshot (.json)",
        ["ResetDefaultLayout"] = "Reset to Default Layout",
        ["ExportSuccess"] = "Layout snapshot exported.",
        ["ImportSuccess"] = "Layout snapshot imported and applied.",
        ["ResetConfirm"] = "Reset all boxes to the default layout?",

        ["AboutDesc"] = "KleeDesker (可莉桌面盒子) is a free, lightweight, open-source Windows desktop organizer inspired by Coodesker 1.0.\nLicensed under MIT — forever free, no ads, no telemetry.",
        ["Save"] = "Save & Apply",
        ["Cancel"] = "Cancel",
        ["OK"] = "OK",
        ["QuickSearchPlaceholder"] = "Search files, shortcuts, and folder portals...",
        ["QuickSearchHint"] = "Up/Down Select · Enter Open · Ctrl+Enter Open Folder · Esc Close"
    };
}
