using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using MaterialDesignThemes.Wpf;

namespace LLPlayer.Services;

/// <summary>
/// 在不改变界面结构的前提下，为应用内固定文案提供本地化。
/// </summary>
public static class UiLocalization
{
    private static bool _initialized;
    private static UiLanguage _language;

    private static readonly IReadOnlyDictionary<string, string> Chinese = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Offline Dictionary"] = "离线词典",
        ["ECDICT English-Chinese dictionary"] = "ECDICT 英汉词典",
        ["Download from ECDICT and build the offline dictionary locally. Download: about 52 MB; allow at least 1 GB free space during installation."] = "从 ECDICT 下载并在本地建立离线词典。下载约 52 MB；安装时请预留至少 1 GB 空间。",
        ["ECDICT source and license"] = "ECDICT 来源与许可",
        ["Download Dictionary"] = "下载词典",
        ["Refresh status"] = "刷新状态",
        ["YouTube verification"] = "YouTube 登录与验证",
        ["Complete verification or sign in yourself below. Only this window's YouTube session will be used when you choose to retry."] = "请在下方手动完成验证或登录。仅在你选择重试时，使用此窗口的 YouTube 登录状态。",
        ["Open page"] = "打开网页",
        ["YouTube video URL"] = "YouTube 视频链接",
        ["Preparing verification window..."] = "正在准备验证窗口……",
        ["Reload"] = "刷新",
        ["Clear sign-in"] = "清除登录状态",
        ["Use this session and retry"] = "使用此登录状态并重试",
        ["Complete verification, then choose Use this session and retry."] = "完成验证后，请点击“使用此登录状态并重试”。",
        ["The page could not load. Check the network and reload. Embedded sign-in may be restricted by YouTube."] = "网页加载失败，请检查网络后刷新。YouTube 也可能限制内嵌窗口登录。",
        ["WebView2 Runtime was not found. Install Microsoft Edge WebView2 Runtime and reopen this window."] = "未找到 WebView2 运行环境。请安装微软 WebView2 运行环境后重新打开此窗口。",
        ["The verification window could not start. Close it and try again."] = "验证窗口启动失败，请关闭后重试。",
        ["Enter a valid HTTPS YouTube video URL."] = "请输入有效的 HTTPS YouTube 视频链接。",
        ["No usable YouTube session was found. Open the video and complete verification first."] = "未获取到可用的 YouTube 会话，请先打开视频并完成验证。",
        ["The session could not be read. Reload the page and try again."] = "无法读取此窗口的登录状态，请刷新网页后重试。",
        ["This window's saved sign-in has been cleared."] = "此窗口保存的登录状态已清除。",
        ["Saved sign-in could not be cleared. Close the window and try again."] = "无法清除保存的登录状态，请关闭窗口后重试。",
        ["Bing translation timeout must be greater than zero."] = "必应翻译的超时时间必须大于零。",
        ["Bing translation endpoint must be a valid HTTPS address."] = "必应翻译接口必须是有效的 HTTPS 地址。",
        ["Too many Bing translation requests. Wait a moment and try again."] = "必应翻译请求过于频繁，请稍后重试。",
        ["Bing translation requires verification or is temporarily unavailable. Try again later or choose another translation service."] = "必应翻译需要验证或暂时不可用，请稍后重试，或选择其他翻译服务。",
        ["Bing translation service is unavailable. Try again later or choose another translation service."] = "必应翻译服务暂时不可用，请稍后重试，或选择其他翻译服务。",
        ["Bing returned an invalid translation response. Try again later or choose another translation service."] = "必应翻译返回的数据无效，请稍后重试，或选择其他翻译服务。",
        ["Bing translation supports up to 1000 characters per request. Select a shorter passage."] = "必应翻译单次最多支持 1000 个字符，请缩短所选内容。",
        ["Bing translation timed out. Check the network and try again."] = "必应翻译请求超时，请检查网络后重试。",
        ["Could not connect to Bing translation. Check the network and try again."] = "无法连接必应翻译，请检查网络后重试。",
        ["OpenSubtitles API"] = "OpenSubtitles 在线字幕",
        ["OpenSubtitles API key"] = "OpenSubtitles API 密钥",
        ["Save API key"] = "保存密钥",
        ["Remove API key"] = "移除密钥",
        ["Get API key"] = "获取密钥",
        ["Get an API key from your OpenSubtitles.com account, then save it here."] = "请从 OpenSubtitles.com 账户获取 API 密钥，在此填写并保存。",
        ["OpenSubtitles API key is configured."] = "已配置 OpenSubtitles API 密钥。",
        ["Enter an OpenSubtitles API key to search and download subtitles."] = "请先填写 OpenSubtitles API 密钥，再搜索和下载字幕。",
        ["The OpenSubtitles API key contains invalid characters."] = "OpenSubtitles API 密钥包含无效字符，请重新复制。",
        ["The saved OpenSubtitles API key cannot be read. Please save it again."] = "无法读取已保存的 OpenSubtitles 密钥，请重新填写并保存。",
        ["API key saved for this Windows user."] = "密钥已加密保存，仅当前 Windows 用户可读取。",
        ["Saved API key removed."] = "已移除保存的密钥。",
        ["Could not save the API key. Check write permissions and try again."] = "无法保存密钥，请检查配置文件的写入权限后重试。",
        ["Found {0} subtitle files."] = "找到 {0} 个字幕文件。",
        ["Only the first 500 results are shown. Refine your search for more precise matches."] = "仅显示前 500 条结果，请缩小搜索范围以获取更准确的匹配。",
        ["Subtitle downloaded. Downloads remaining: {0}."] = "字幕下载完成，剩余下载额度：{0}。",
        ["Subtitle downloaded."] = "字幕下载完成。",
        ["The subtitle file ID is invalid. Please search again."] = "字幕文件编号无效，请重新搜索。",
        ["OpenSubtitles returned an unsafe download address."] = "OpenSubtitles 返回了不安全的下载地址，已阻止访问。",
        ["OpenSubtitles returned an unsafe API redirect."] = "OpenSubtitles 返回了不安全的接口跳转，已阻止发送密钥。",
        ["The subtitle service response is too large."] = "字幕服务返回的内容超过大小限制。",
        ["OpenSubtitles rejected the API key. Check that the key is valid and enabled."] = "OpenSubtitles 拒绝了 API 密钥，请检查密钥是否有效并已启用。",
        ["The OpenSubtitles download allowance is exhausted. Try again after the quota resets."] = "OpenSubtitles 下载额度已用完，请在额度重置后重试。",
        ["OpenSubtitles is receiving too many requests. Wait a moment before trying again."] = "OpenSubtitles 请求过于频繁，请稍后重试。",
        ["This subtitle is no longer available. Please search again."] = "该字幕已不可用，请重新搜索。",
        ["OpenSubtitles is temporarily unavailable. Please try again later."] = "OpenSubtitles 服务暂时不可用，请稍后重试。",
        ["OpenSubtitles returned an invalid subtitle response."] = "OpenSubtitles 返回的字幕数据格式无效。",
        ["Could not connect to OpenSubtitles. Check the network and try again."] = "无法连接 OpenSubtitles，请检查网络后重试。",
        ["The OpenSubtitles request timed out. Please try again."] = "OpenSubtitles 请求超时，请重试。",
        ["About"] = "关于",
        ["Chinese"] = "中文",
        ["Japanese"] = "日语",
        ["The translation service is not ready. Check the selected provider, address and credentials in settings."] = "翻译服务尚未就绪。请在设置中检查所选服务、接口地址和凭据。",
        ["The operation could not be completed. Check the settings and try again. Hover over this message to view technical details."] = "操作未能完成。请检查设置后重试；悬停此提示可查看错误详情。",
        ["Open a video before loading subtitles."] = "请先打开视频，再加载字幕。",
        ["The online-video parser is unavailable. Check the plugin files and reopen the video."] = "在线视频解析器不可用。请检查解析插件文件，然后重新打开视频。",
        ["The website refused access. Check that the video is available in your browser, then try again."] = "视频网站拒绝访问。请先在浏览器中确认该视频可用，再重试。",
        ["The media or subtitle was not found. Check its path or address and select it again."] = "找不到媒体或字幕资源。请检查文件路径或网址，并重新选择。",
        ["The file or folder cannot be accessed. Check its permissions or select another location."] = "无法访问文件或目录。请检查读取权限，或选择其他位置。",
        ["The connection timed out. Check the network and retry, or open a local video."] = "连接超时。请检查网络后重试，或打开本地视频。",
        ["A secure connection could not be established. Check the system network environment and try again."] = "无法建立安全连接。请检查系统网络环境后重试。",
        ["The recognition engine or language model is not ready. Check the ASR or OCR settings."] = "识别引擎或语言模型尚未就绪。请检查语音识别或文字识别设置。",
        ["The media could not be read. Check for a damaged file or a webpage link that needs the online-video parser."] = "无法读取媒体内容。请检查文件是否损坏；若输入的是视频网页链接，请确认在线视频解析插件可用。",
        ["The media or subtitle could not be opened. Try another source or check the playback settings."] = "无法打开媒体或字幕。请尝试其他资源，或检查播放设置；悬停此提示可查看错误详情。",
        ["No subtitles matched the primary ({0}) or secondary ({1}) preference. Select subtitles manually from the subtitle menu."] = "未找到符合主字幕（{0}）和副字幕（{1}）偏好的字幕。请从字幕菜单手动选择。",
        ["No subtitles matched the primary preference ({0}). Select subtitles manually from the subtitle menu."] = "未找到符合主字幕语言偏好（{0}）的字幕。请从字幕菜单手动选择。",
        ["No subtitles matched the secondary preference ({0}). Select subtitles manually from the subtitle menu."] = "未找到符合副字幕语言偏好（{0}）的字幕。请从字幕菜单手动选择。",
        ["Local subtitle search was incomplete."] = "本地字幕搜索未能完整完成。",
        ["No permission to read subtitle folder: {0}"] = "没有读取字幕目录的权限：{0}",
        ["Subtitle search folder does not exist: {0}"] = "字幕搜索目录不存在：{0}",
        ["Subtitle search needs a valid local media path or folder: {0}"] = "字幕搜索需要有效的本地媒体路径或目录：{0}",
        ["Subtitle folder could not be read: {0}"] = "无法读取字幕目录：{0}",
        ["Action"] = "操作",
        ["Add"] = "添加",
        ["Alignment"] = "对齐方式",
        ["Always On Top"] = "窗口置顶",
        ["Apply"] = "应用",
        ["Aspect Ratio"] = "画面比例",
        ["ASR"] = "语音识别",
        ["Pause / Resume ASR"] = "暂停／恢复语音识别",
        ["ASR settings"] = "语音识别设置",
        ["Audio"] = "音频",
        ["Audio Frames Max"] = "音频帧最大数",
        ["Audio Language (Priority to the above)"] = "音频语言（优先于上项）",
        ["Audio language can be set manually. If automatic detection is used, it will take precedence."] = "可手动设置音频语言；若使用自动检测，将优先采用自动检测结果。",
        ["Audio Streams"] = "音频流",
        ["Auto-Translate"] = "自动翻译",
        ["Article building failed: {0}"] = "文章整理失败：{0}",
        ["Article export failed: {0}"] = "文章导出失败：{0}",
        ["Article exported to {0}."] = "文章已导出到 {0}。",
        ["Building article..."] = "正在整理文章……",
        ["Subtitle source changed. Build the article again."] = "字幕来源已切换，请重新生成文章。",
        ["The video changed. Build the article again to enable timestamp jumps."] = "视频已切换，请重新生成文章以启用时间戳跳转。",
        ["ASR or OCR is still running. This article contains captions available so far; build it again after processing completes."] = "语音识别或 OCR 仍在运行。当前文章仅包含已生成的字幕，处理完成后请重新生成。",
        ["Auto Text Copy Target"] = "自动复制文本目标",
        ["Auto Detect"] = "自动检测",
        ["Auto Set"] = "自动设置",
        ["Available Languages"] = "可用语言",
        ["Background Color"] = "背景颜色",
        ["Background Opacity"] = "背景不透明度",
        ["Bitmap Position (Primary) (0-150%)"] = "位图位置（主字幕，0–150%）",
        ["Bitmap Scale (Primary)"] = "位图缩放（主字幕）",
        ["Bitmap Scale (Secondary)"] = "位图缩放（副字幕）",
        ["Buffer Duration Max (ms)"] = "最大缓冲时长（毫秒）",
        ["Buffer Duration Min (ms)"] = "最小缓冲时长（毫秒）",
        ["Bottom"] = "底部",
        ["Cancel"] = "取消",
        ["Center"] = "居中",
        ["Change Font Size"] = "更改字体大小",
        ["Chapters"] = "章节",
        ["Cheat Sheet"] = "快捷键说明",
        ["Check"] = "检查",
        ["Clear search (Esc)"] = "清除搜索（Esc）",
        ["Close"] = "关闭",
        ["Close the dialog without saving to the config file. The changes are reflected until restart."] = "关闭窗口但不保存到配置文件。更改会在重启前保持有效。",
        ["Code"] = "代码",
        ["Commit: "] = "提交：",
        ["Commit:"] = "提交：",
        ["Common: "] = "通用：",
        ["Configure"] = "配置",
        ["Copy path"] = "复制路径",
        ["Copy to Clipboard"] = "复制到剪贴板",
        // 划词菜单由用户配置动态生成，默认标题在弹出时本地化。
        ["Copy"] = "复制",
        ["Copy All"] = "复制全部",
        ["Search Google"] = "使用 Google 搜索",
        ["Search Wiktionary"] = "在维基词典中搜索",
        ["Search Longman"] = "在朗文词典中搜索",
        ["Copy version to clipboard"] = "复制版本信息到剪贴板",
        ["Copy words on selected"] = "复制所选文字",
        ["Copy the text subtitle to the clipboard when it changes.\nNote that this does not work for bitmap subtitles. In that case, please use OCR to convert them to text."] = "文本字幕变化时自动复制到剪贴板。\n此功能不适用于位图字幕，请先使用 OCR 将其转换为文本。",
        ["Current Color"] = "当前颜色",
        ["Debug"] = "调试",
        ["Default Device"] = "默认设备",
        ["Default Volume (%)"] = "默认音量（%）",
        ["Decoder Threads"] = "解码线程数",
        ["Decrease"] = "减小",
        ["Deinterlace"] = "去隔行",
        ["Delay (ms)"] = "延迟（毫秒）",
        ["Delete"] = "删除",
        ["Description"] = "说明",
        ["Details"] = "详细信息",
        ["Device"] = "设备",
        ["Devices"] = "设备",
        ["Disable"] = "禁用",
        ["Download"] = "下载",
        ["Download Engine"] = "下载引擎",
        ["Download Model"] = "下载模型",
        ["Download subtitles"] = "下载字幕",
        ["ASR ({0})"] = "语音识别（{0}）",
        ["Delay ({0})"] = "延迟（{0}）",
        ["Delay 1st ({0})"] = "主字幕延迟（{0}）",
        ["Delay 2nd ({0})"] = "副字幕延迟（{0}）",
        ["Distance ({0})"] = "间距（{0}）",
        ["Build an article before exporting."] = "请先生成文章再导出。",
        ["Build article"] = "生成文章",
        ["Downloaded Languages"] = "已下载语言",
        ["Duration"] = "时长",
        ["Embedded"] = "内嵌",
        ["Enabled"] = "已启用",
        ["Endpoint"] = "服务地址",
        ["Error"] = "错误",
        ["Error Message"] = "错误信息",
        ["Exception Details"] = "异常详情",
        ["Exit App"] = "退出应用",
        ["Export"] = "导出",
        ["Export subtitles as SRT"] = "导出字幕为 SRT",
        ["Export article"] = "导出文章",
        ["External"] = "外部",
        ["Extra Arguments"] = "额外参数",
        ["Fallback Source Language (Primary)"] = "备用源语言（主字幕）",
        ["Fallback Source Language (Secondary)"] = "备用源语言（副字幕）",
        ["FFmpeg"] = "FFmpeg",
        ["FileName"] = "文件名",
        ["Filters"] = "滤镜",
        ["Font Color"] = "字体颜色",
        ["Font Color (2nd)"] = "副字幕颜色",
        ["Font Size"] = "字体大小",
        ["Font Size (1st)"] = "主字幕字号",
        ["Font Size (2nd)"] = "副字幕字号",
        ["Font size decrease"] = "减小字号",
        ["Font size increase"] = "增大字号",
        ["Fonts"] = "字体",
        ["Format"] = "格式",
        ["From 1st"] = "来自主字幕",
        ["From 2nd"] = "来自副字幕",
        ["Get Models"] = "获取模型",
        ["Global"] = "全局",
        ["Global Unknown Error"] = "全局未知错误",
        ["Unhandled Exception: "] = "未处理的异常：",
        ["Unknown Error"] = "未知错误",
        ["HDR to SDR Method"] = "HDR 转 SDR 方法",
        ["Idle Timeout (ms)"] = "空闲超时（毫秒）",
        ["Ignore Line Break"] = "忽略换行",
        ["HW Acceleration"] = "硬件加速",
        ["Increase"] = "增加",
        ["Key"] = "按键",
        ["Keyboard"] = "键盘",
        ["Keys"] = "快捷键",
        ["Language"] = "界面语言",
        ["Language settings"] = "界面语言设置",
        ["Left"] = "左侧",
        ["Load"] = "加载",
        ["Loading..."] = "正在加载…",
        ["Log File"] = "日志文件",
        ["Log Level"] = "日志级别",
        ["Log Level (ffmpeg)"] = "FFmpeg 日志级别",
        ["Logging"] = "日志",
        ["Loop Playback"] = "循环播放",
        ["Manual"] = "手动",
        ["Mouse"] = "鼠标",
        ["Mouse Wheel to Volume Up/Down"] = "滚轮调节音量",
        ["Middle Click to Seek Subtitle"] = "中键跳转到当前字幕",
        ["Ctrl + Middle Click to Reset Zoom"] = "Ctrl＋中键重置缩放",
        ["Ctrl + Wheel Click"] = "Ctrl＋中键点击",
        ["Reset Zoom"] = "重置缩放",
        ["Rotation ({0}°)"] = "旋转（{0}°）",
        ["Click the video once to toggle playback after the system double-click interval."] = "单击画面后等待系统双击间隔，再切换播放状态。",
        ["Double click the video to toggle full screen."] = "双击画面切换全屏。",
        ["Scroll over the video without Ctrl or Shift to adjust volume."] = "在画面上滚动滚轮调节音量；按住 Ctrl 或 Shift 时用于其他操作。",
        ["Middle click seeks to the current primary subtitle."] = "按鼠标中键跳转到当前主字幕。",
        ["Hold Ctrl and middle click to reset video zoom."] = "按住 Ctrl 并点击鼠标中键可重置画面缩放。",
        ["Search local subtitle files"] = "搜索本地字幕文件",
        ["Pause or resume speech recognition while keeping generated subtitles."] = "暂停或恢复语音识别，已生成字幕会保留。",
        ["Found {0} local subtitle candidate(s). Select from the subtitle menu."] = "找到 {0} 个本地字幕候选，请从字幕菜单选择。",
        ["No new local subtitles were found. Existing candidates remain available in the subtitle menu."] = "没有找到新的本地字幕，已有候选仍可从字幕菜单选择。",
        ["No local subtitle candidates were found."] = "没有找到本地字幕候选。",
        ["Local subtitle search failed: {0}"] = "本地字幕搜索失败：{0}",
        ["Preferred Primary Language"] = "主字幕首选语言",
        ["Preferred Secondary Language"] = "副字幕首选语言",
        ["Mute / Unmute"] = "静音／取消静音",
        ["Name"] = "名称",
        ["Next Playlist Item"] = "下一个播放列表项目",
        ["No Supported Service"] = "没有受支持的服务",
        ["OCR"] = "文字识别",
        ["OCR Engine (Primary)"] = "OCR 引擎（主字幕）",
        ["OCR Engine (Secondary)"] = "OCR 引擎（副字幕）",
        ["Off"] = "关闭",
        ["On"] = "开启",
        ["Open File"] = "打开文件",
        ["Open Folder"] = "打开文件夹",
        ["Open Settings"] = "打开设置",
        ["Open a video before building an article."] = "请先打开视频再整理文章。",
        ["Open Timeout (ms)"] = "打开超时（毫秒）",
        ["Order"] = "顺序",
        ["OS"] = "操作系统",
        ["OS Architecture: "] = "操作系统架构：",
        ["OS Architecture:"] = "操作系统架构：",
        ["Paste URL"] = "粘贴网址",
        ["Path"] = "路径",
        ["Play / Pause"] = "播放／暂停",
        ["Player"] = "播放器",
        ["Player UI"] = "播放器界面",
        ["Position Alignment"] = "位置对齐",
        ["Position Alignment (When Dual)"] = "双字幕位置对齐",
        ["Position Offset (%)"] = "位置偏移（%）",
        ["Position ({0})"] = "位置（{0}）",
        ["Plugin"] = "插件",
        ["Plugins"] = "插件",
        ["Position / Size"] = "位置／大小",
        ["Primary Color"] = "主色",
        ["Primary Subtitles"] = "主字幕",
        ["Subtitle source"] = "字幕来源",
        ["Primary subtitle"] = "主字幕",
        ["Secondary subtitle"] = "副字幕",
        ["Playlist"] = "播放列表",
        ["Subtitle Article"] = "字幕文章",
        ["Create article from subtitles"] = "从字幕整理文章",
        ["Built {0} article paragraph(s). You can edit the text and jump by timestamp."] = "已生成 {0} 个文章段落，可编辑文本并按时间戳跳回视频。",
        ["No text subtitles are available. Load a text subtitle or run ASR/OCR first."] = "没有可用的文本字幕，请先加载文本字幕或运行语音识别／OCR。",
        ["Choose a subtitle source and build an article."] = "选择字幕来源并生成文章。",
        ["Jump to this point in the video"] = "跳转到视频中的此时间点",
        ["Process Architecture: "] = "进程架构：",
        ["Process Architecture:"] = "进程架构：",
        ["Rate"] = "速率",
        ["Record"] = "录制",
        ["Reset"] = "重置",
        ["Reset to default"] = "恢复默认值",
        ["Restart App"] = "重启应用",
        ["Right Click"] = "右键单击",
        ["Save & Close"] = "保存并关闭",
        ["Save &amp; Close"] = "保存并关闭",
        ["Search"] = "搜索",
        ["Search (Ctrl+F)"] = "搜索（Ctrl+F）",
        ["Search Local Paths"] = "搜索本地路径",
        ["Search subtitles..."] = "搜索字幕…",
        ["Search subtitles"] = "搜索字幕",
        ["Secondary Color"] = "辅助色",
        ["Secondary Subtitles"] = "副字幕",
        ["Seek Accurate Fix Margin (ms)"] = "精确跳转修正边距（毫秒）",
        ["SeekBar FadeIn Time (ms)"] = "进度条淡入时间（毫秒）",
        ["SeekBar FadeOut Time (ms)"] = "进度条淡出时间（毫秒）",
        ["SeekBar Height"] = "进度条高度",
        ["SeekBar Thumb Height"] = "进度条滑块高度",
        ["SeekBar Track Height"] = "进度条轨道高度",
        ["Seek"] = "跳转",
        ["Select Model:"] = "选择模型：",
        ["Select OCR Engine"] = "选择 OCR 引擎",
        ["Select specific region"] = "选择特定地区",
        ["Settings"] = "设置",
        ["Show Debug"] = "显示调试信息",
        ["Show Sidebar"] = "显示侧边栏",
        ["Show SeekBar only when MouseOver"] = "仅在鼠标悬停时显示进度条",
        ["Sidebar Left"] = "侧边栏置左",
        ["Sidebar Width"] = "侧边栏宽度",
        ["Single Click to Play/Pause"] = "单击播放／暂停",
        ["Size"] = "大小",
        ["Size ({0})"] = "字号（{0}）",
        ["Size 1st ({0})"] = "主字幕字号（{0}）",
        ["Size 2nd ({0})"] = "副字幕字号（{0}）",
        ["Source Language Region"] = "源语言地区",
        ["Specify idle time in milliseconds to hide seek bar and mouse cursor"] = "设置隐藏进度条和鼠标光标的空闲时间（毫秒）。",
        ["Streams"] = "流",
        ["Subtitles"] = "字幕",
        ["Subtitles (Position/Size)"] = "字幕（位置／大小）",
        ["Subtitles Sidebar"] = "字幕侧边栏",
        ["Subtitles Auto Copy"] = "自动复制字幕",
        ["Subtitles Fonts"] = "字幕字体",
        ["Subtitles Language"] = "字幕语言",
        ["Subtitles Position Up/Down"] = "字幕位置上移／下移",
        ["Subtitles Size Increase/Decrease"] = "字幕字号增大／减小",
        ["Take a Snapshot"] = "截取画面",
        ["Tesseract OCR"] = "Tesseract OCR",
        ["Themes"] = "主题",
        ["Timeout (ms)"] = "超时（毫秒）",
        ["Title"] = "标题",
        ["Toggle Fullscreen"] = "切换全屏",
        ["Toggle Play/Pause"] = "切换播放／暂停",
        ["Top"] = "顶部",
        ["Translate"] = "翻译",
        ["Translated"] = "已翻译",
        ["Translation Engine"] = "翻译引擎",
        ["Translation Language"] = "翻译语言",
        ["Translation Parameters"] = "翻译参数",
        ["Type"] = "类型",
        ["Up"] = "上",
        ["Using libraries"] = "使用的库",
        ["Version: "] = "版本：",
        ["Version:"] = "版本：",
        ["Video"] = "视频",
        ["Video Acceleration"] = "视频加速",
        ["Video Frames Max"] = "视频帧最大数",
        ["Video Processor"] = "视频处理器",
        ["Video Streams"] = "视频流",
        ["Visibility"] = "可见性",
        ["Volume Up / Down"] = "音量增大／减小",
        ["Wheel"] = "滚轮",
        ["Wheel Click"] = "单击滚轮",
        ["Width (1-100%)"] = "宽度（1–100%）",
        ["Word Action"] = "划词操作",
        ["Word Actions"] = "划词操作",
        ["Word Lookup"] = "查词",
        ["Word Click Action:"] = "点击单词时的操作：",
        ["Accurate"] = "精确",
        ["Add Clipboard"] = "添加剪贴板操作",
        ["Add ClipboardAll"] = "添加复制全部操作",
        ["Add Search"] = "添加搜索操作",
        ["Adjust the delay so that this subtitle is currently playing."] = "调整延迟，使当前字幕与播放位置同步。",
        ["Always Seek Accurate"] = "始终精确跳转",
        ["API Key"] = "API 密钥",
        ["API Key (optional)"] = "API 密钥（可选）",
        ["App"] = "应用",
        ["AudioContextSize"] = "音频上下文大小",
        ["Available Options"] = "可用选项",
        ["Background Opacity (2nd)"] = "副字幕背景不透明度",
        ["Bitmap Scale Offset (%)"] = "位图缩放偏移（%）",
        ["Clone App"] = "克隆应用",
        ["Clone Row"] = "克隆行",
        ["Copy Debug Command"] = "复制调试命令",
        ["Copy Help Command"] = "复制帮助命令",
        ["Delay Offset1 (ms)"] = "延迟偏移 1（毫秒）",
        ["Delay Offset1 (ms) "] = "延迟偏移 1（毫秒）",
        ["Delay Offset2 (ms)"] = "延迟偏移 2（毫秒）",
        ["Delay Primary (ms)"] = "主字幕延迟（毫秒）",
        ["Delay Secondary (ms)"] = "副字幕延迟（毫秒）",
        ["Delete Row"] = "删除行",
        ["Distance Offset"] = "间距偏移",
        ["Do Action"] = "执行操作",
        ["Do last search on selected"] = "对所选文字执行上次搜索",
        ["Double Click to FullScreen"] = "双击切换全屏",
        ["Double Rate"] = "双倍速度",
        ["Down"] = "下",
        ["DownloadsCnt"] = "下载次数",
        ["Export UTF8 with BOM"] = "导出带 BOM 的 UTF-8",
        ["FFmpeg Load Profile"] = "FFmpeg 加载配置",
        ["Fire an action"] = "触发操作",
        ["Fire an action with the menu open"] = "打开菜单时触发操作",
        ["Fix Overflow Bottom Margin (0-100%)"] = "修正底部溢出边距（0–100%）",
        ["Flip"] = "翻转",
        ["Font Size Offset"] = "字号偏移",
        ["Fonts (2nd)"] = "副字幕字体",
        ["Fonts..."] = "字体…",
        ["Hello API"] = "测试 API",
        ["Horizontal Flip"] = "水平翻转",
        ["Input Enter"] = "输入后按回车",
        ["Keys > Offset"] = "快捷键 > 偏移",
        ["Last Word Action (Search)"] = "上次划词操作（搜索）",
        ["Launch App"] = "启动应用",
        ["Left Click"] = "左键单击",
        ["Left Click with Ctrl"] = "Ctrl + 左键单击",
        ["Left DoubleClick"] = "左键双击",
        ["Left Drag"] = "左键拖动",
        ["LLM Parameters"] = "大语言模型参数",
        ["LLPlayer cannot exist without the following libraries!"] = "LLPlayer 的运行离不开以下库！",
        ["Loaded Option: "] = "已加载选项：",
        ["Loaded Option:"] = "已加载选项：",
        ["Log Cached Lines"] = "日志缓存行数",
        ["Mask subtitles after current (to prevent spoiler)"] = "隐藏当前字幕后的内容（避免剧透）",
        ["Max Latency (ms)"] = "最大延迟（毫秒）",
        ["Max Translate Concurrency"] = "最大并发翻译数",
        ["Max Translate Count (Backward)"] = "向后最大翻译条数",
        ["Max Translate Count (Forward)"] = "向前最大翻译条数",
        ["Max Volume (1-1000%)"] = "最大音量（1–1000%）",
        ["MaxTokensPerSegment"] = "每段最大令牌数",
        ["Media title on Seekbar"] = "进度条显示媒体标题",
        ["Microsoft OCR"] = "微软 OCR",
        ["Modifier:"] = "修饰键：",
        ["Move Down (right selected libraries)"] = "下移（右侧已选库）",
        ["Move Left"] = "左移",
        ["Move Right"] = "右移",
        ["Move Up (right selected libraries)"] = "上移（右侧已选库）",
        ["Move Video Viewport"] = "移动视频视口",
        ["NoContext"] = "不使用上下文",
        ["NoSpeechThreshold"] = "无语音阈值",
        ["Offset"] = "偏移",
        ["On Context Menu"] = "在右键菜单中",
        ["On Text Subtitles (including sidebar)"] = "在文本字幕中（含侧边栏）",
        ["On Video"] = "在视频上",
        ["Open Context Menu"] = "打开右键菜单",
        ["Open file dialog"] = "打开文件选择窗口",
        ["Open next"] = "打开下一个",
        ["Open path"] = "打开路径",
        ["Open prev"] = "打开上一个",
        ["PDIC Executable Path"] = "PDIC 可执行文件路径",
        ["Phrase Lookup"] = "短语查询",
        ["Player Timeout (For Live Stream)"] = "播放器超时（直播）",
        ["Please configure the settings in advance in the Translate tab."] = "请先在“翻译”选项卡中完成设置。",
        ["Previous Playlist Item"] = "上一个播放列表项目",
        ["Primary/Secondary Distance"] = "主／副字幕间距",
        ["Profile Mismatch"] = "配置不匹配",
        ["Query:"] = "查询：",
        ["Read Live Timeout (ms)"] = "读取直播超时（毫秒）",
        ["Read Timeout (ms)"] = "读取超时（毫秒）",
        ["Region (optional)"] = "地区（可选）",
        ["Reset ..."] = "重置…",
        ["Reset all"] = "全部重置",
        ["Reset from 1st"] = "从主字幕重置",
        ["Reset..."] = "重置…",
        ["Reverse Playback"] = "反向播放",
        ["Same as Primary"] = "与主字幕相同",
        ["SDR Display Nits"] = "SDR 显示亮度（尼特）",
        ["Seek Offset1 (ms)"] = "跳转偏移 1（毫秒）",
        ["Seek Offset2 (ms)"] = "跳转偏移 2（毫秒）",
        ["Seek Offset3 (ms)"] = "跳转偏移 3（毫秒）",
        ["Seek Offset4 (ms)"] = "跳转偏移 4（毫秒）",
        ["Seek Timeout (ms)"] = "跳转超时（毫秒）",
        ["Seek to current subtitle if available"] = "如可用则跳转到当前字幕",
        ["Seek to the next subtitle or forwards"] = "跳转到下一条字幕或向前跳转",
        ["Seek to the previous subtitle or backwards"] = "跳转到上一条字幕或向后跳转",
        ["Selected Languages (by priority)"] = "按优先级选择的语言",
        ["Selected Options (Priority to the above)"] = "已选选项（优先于上项）",
        ["Sentence Lookup"] = "句子查询",
        ["Separator Max Width"] = "分隔符最大宽度",
        ["Set Default"] = "设为默认",
        ["Several actions on a current video"] = "对当前视频执行的操作",
        ["Shortcut"] = "快捷方式",
        ["Show Original Text when translating enabled"] = "启用翻译时显示原文",
        ["Speed Offset1"] = "速度偏移 1",
        ["Speed Offset2"] = "速度偏移 2",
        ["Speed (x{0})"] = "速度（×{0}）",
        ["SplitOnWord"] = "按词拆分",
        ["Stroke Color"] = "描边颜色",
        ["Stroke Thickness"] = "描边粗细",
        ["Subs Downloader"] = "字幕下载器",
        ["Subs Exporter"] = "字幕导出器",
        ["Subtitle"] = "字幕",
        ["Subtitle Padding"] = "字幕内边距",
        ["Subtitles > ASR"] = "字幕 > 语音识别",
        ["Subtitles > OCR"] = "字幕 > 文字识别",
        ["Subtitles > Position / Size"] = "字幕 > 位置／大小",
        ["Subtitles > Translate"] = "字幕 > 翻译",
        ["Subtitles > Word Action"] = "字幕 > 划词操作",
        ["Subtitles Language Auto-Open (Priority to the above)"] = "自动打开字幕语言（优先于上项）",
        ["Super Resolution"] = "超分辨率",
        ["Swap sidebar position"] = "交换侧边栏位置",
        ["Timeout Health (ms)"] = "健康检查超时（毫秒）",
        ["Toggle hiding after current subtitles"] = "切换隐藏当前字幕后的内容",
        ["Toggle Primary / Secondary"] = "切换主／副字幕",
        ["Toggle Sub Sidebar"] = "切换字幕侧边栏",
        ["Toggle to show original text when translating enabled"] = "切换翻译时显示原文",
        ["Translation Chat Config (for LLM API such as Ollama, OpenAI, etc...)"] = "翻译聊天配置（适用于 Ollama、OpenAI 等大语言模型 API）",
        ["Use Filters"] = "使用滤镜",
        ["Use Separate 2nd Fonts"] = "副字幕使用单独字体",
        ["V.Sync"] = "垂直同步",
        ["Vertical Flip"] = "垂直翻转",
        ["Vertical Position (-25%-150%)"] = "垂直位置（-25%–150%）",
        ["Vertical Resolution Max"] = "最大垂直分辨率",
        ["Volume 50%"] = "音量 50%",
        ["Volume Offset"] = "音量偏移",
        ["Wheel to Volume Up/Down"] = "滚轮调节音量",
        ["When Dual"] = "双字幕时",
        ["Whisper Common"] = "Whisper 通用",
        ["whisper.cpp config"] = "whisper.cpp 配置",
        ["whisper.cpp hardware options (Required to restart to apply changes)"] = "whisper.cpp 硬件选项（需要重启后生效）",
        ["With UTF8 BOM"] = "带 UTF-8 BOM",
        ["Word Actions (Search/Copy)"] = "划词操作（搜索／复制）",
        ["Word Context Menu"] = "单词右键菜单",
        ["Word Special Actions for Japanese"] = "日语单词特殊操作",
        ["Word Translation Engine"] = "单词翻译引擎",
        ["Year"] = "年份",
        ["Yes"] = "是",
        ["Zero Latency"] = "零延迟",
        ["Zoom In"] = "放大",
        ["Zoom In / Out"] = "放大／缩小",
        ["Zoom ({0}%)"] = "缩放（{0}%）",
        ["Zoom out"] = "缩小",
        ["Zoom Reset"] = "重置缩放",
        ["Zoom Unit"] = "缩放单位",
        ["Zoom Unit (%)"] = "缩放单位（%）",
        ["Open Next File"] = "打开下一个文件",
        ["Open Previous File"] = "打开上一个文件",
        ["Open Folder or URL of the currently opened file"] = "打开当前文件所在文件夹或网址",
        ["Subtitles Position Up"] = "字幕位置上移",
        ["Subtitles Position Down"] = "字幕位置下移",
        ["Subtitles Size Increase"] = "增大字幕字号",
        ["Subtitles Size Decrease"] = "减小字幕字号",
        ["Primary Subtitles Size Increase"] = "增大主字幕字号",
        ["Primary Subtitles Size Decrease"] = "减小主字幕字号",
        ["Secondary Subtitles Size Increase"] = "增大副字幕字号",
        ["Secondary Subtitles Size Decrease"] = "减小副字幕字号",
        ["Primary/Secondary Subtitles Distance Increase"] = "增大主／副字幕间距",
        ["Primary/Secondary Subtitles Distance Decrease"] = "减小主／副字幕间距",
        ["Copy All Subtiltes Text"] = "复制全部字幕文本",
        ["Copy Primary Subtiltes Text"] = "复制主字幕文本",
        ["Copy Secondary Subtiltes Text"] = "复制副字幕文本",
        ["Toggle Auto Subtitles Text Copy"] = "切换自动复制字幕文本",
        ["Toggle Primary / Secondary in Subtitles Sidebar"] = "在字幕侧边栏切换主／副字幕",
        ["Toggle to show original text in Subtitles Sidebar"] = "在字幕侧边栏切换显示原文",
        ["Activate Subtitles Search in Sidebar"] = "激活侧边栏字幕搜索",
        ["Toggle Subitltes Sidebar"] = "切换字幕侧边栏",
        ["Toggle Debug Overlay"] = "切换调试叠加层",
        ["Toggle Always On Top"] = "切换窗口置顶",
        ["Open Settings Window"] = "打开设置窗口",
        ["Open Subtitles Downloader Window"] = "打开字幕下载窗口",
        ["Open Subtitles Exporter Window"] = "打开字幕导出窗口",
        ["Open Cheat Sheet Window"] = "打开快捷键说明窗口",
        ["Launch New Application"] = "启动新应用实例",
        ["Launch Clone Application"] = "启动克隆应用实例",
        ["Restart Application"] = "重启应用",
        ["Exit Application"] = "退出应用",
        ["[Is English Model]"] = "[英语专用模型]",
        ["Manual Engine Path"] = "手动指定引擎路径",
        ["Manual Model Directory"] = "手动指定模型目录",
        ["  Search Local Paths"] = "  搜索本地路径",
        ["0 for Auto"] = "0 表示自动",
        ["1st Visible"] = "第一个可见",
        ["2nd Visible"] = "第二个可见",
        ["An upper bound for the number of tokens that can be generated for a completion, including visible output tokens and reasoning tokens."] = "一次生成可使用的最大令牌数，包含可见输出令牌和推理令牌。",
        ["Automatically detects language from text subtitle. Accurate language identification allows for the translation function. Memory usage will increase slightly."] = "自动从文本字幕识别语言。准确的语言识别可启用翻译功能，但会略微增加内存占用。",
        ["Default: Whisper\\Faster-Whisper-XXL\\faster-whisper-xxl.exe"] = "默认：Whisper\\Faster-Whisper-XXL\\faster-whisper-xxl.exe",
        ["Default: whispermodels\\"] = "默认：whispermodels\\",
        ["If enabled, automatic subtitles such as those on YouTube are automatically opened. If disabled, they will be added but not auto-open."] = "启用后会自动打开 YouTube 等来源的自动字幕；禁用后字幕会被添加，但不会自动打开。",
        ["If enabled, internal bitmap subtitles can be displayed in the sidebar. and internal bitmap subtitles are always displayed during seek, However, memory usage will increase."] = "启用后可在侧边栏显示内嵌位图字幕，跳转时也会始终显示；但会增加内存占用。",
        ["If enabled, subtitle files in the same path as the media file are automatically opened. The following subtitle files will be opened."] = "启用后会自动打开与媒体文件同路径的字幕文件。以下字幕文件将被打开。",
        ["If this is switched on, the seek bar is only displayed on mouse-over; if it is switched off, it is displayed when the cursor is moved."] = "启用后仅在鼠标悬停时显示进度条；关闭后移动鼠标即可显示。",
        ["If you run it again when it is already enabled, subtitles will be regenerated from the playback position."] = "已启用时再次运行，会从当前播放位置重新生成字幕。",
        ["IsKeyUp"] = "按键抬起",
        ["Larger models increase load and accuracy. Please choose the appropriate model for your hardware. Models ending in .en are only available in English."] = "更大的模型会提高负载和准确率，请按硬件能力选择。以 .en 结尾的模型仅支持英语。",
        ["Parameter for how many MB of audio to accumulate and pass to ASR. Increasing it increase memory usage and may cause natural breaks in sentences."] = "传递给语音识别前累积的音频大小（MB）。增大此值会提高内存占用，并可能让句子在自然位置断开。",
        ["Parameter for how many seconds to wait to accumulate and pass to ASR. It is the real time, not the audio time. This parameter is ORed with Audio Chunk Size, and is used for when the size of the video is small, such as in the case of live video."] = "传递给语音识别前等待累积音频的秒数。这是现实时间而非音频时间；它与音频块大小取任一条件满足，适用于直播等音频数据较小的场景。",
        ["Prompt to send to chat. Certain strings will be replaced by the following."] = "发送给聊天模型的提示词。其中部分字符串会替换为以下内容。",
        ["Separator to be displayed when dual subtitles are used. If you do not want to display it, set it to 0."] = "双字幕时显示的分隔符。不希望显示时请设为 0。",
        ["Set your native language. It will be translated into that language. If it is in the same language as the video, it will not be translated. Some engines do not support certain languages."] = "设置你的母语，字幕会翻译成该语言。若它与视频语言相同，则不会翻译；部分引擎不支持某些语言。",
        ["Sets the maximum width of the subtitle; if set to 0, no limit is set."] = "设置字幕最大宽度；设为 0 表示不限制。",
        ["Specifies the GPU device number to be used, index starting from 0. The first device is used by default."] = "指定要使用的 GPU 设备编号，索引从 0 开始；默认使用第一块设备。",
        ["Specify additional folder paths to open subtitles, separated by semicolons. If left blank, subtitles will be opened only from the current directory. Folder case is ignored. Both relative and absolute paths can be specified."] = "指定额外的字幕搜索文件夹，以分号分隔。留空时仅从当前目录打开字幕；文件夹路径不区分大小写，支持相对和绝对路径。",
        ["Specify the full path to faster-whisper-xxl.exe or whisper-faster.exe."] = "指定 faster-whisper-xxl.exe 或 whisper-faster.exe 的完整路径。",
        ["Specify the number of threads. This will increase the load, but will speed up subtitle generation. Do not specify more than CPU threads."] = "指定线程数。线程数增加会提高负载，但会加快字幕生成；请勿超过 CPU 线程数。",
        ["The model is automatically downloaded at the first run. Note that if the size is large, it will take longer. Models starting with distil- and ending in .en are only available in English."] = "模型会在首次运行时自动下载。模型较大时下载耗时更长；以 distil- 开头且以 .en 结尾的模型仅支持英语。",
        ["The number of subtitles to be sent together. Increasing the number increases the accuracy of the translation, but also the load and tokens."] = "一次共同发送的字幕条数。增加条数可提高翻译准确度，但也会增加负载和令牌消耗。",
        ["Translated into English using Whisper's built-in translation engine. Only English is supported. If you want to translate into another language, you can use the LLPlayer's translation engine."] = "使用 Whisper 内置翻译引擎翻译为英语，仅支持英语。如需翻译为其他语言，请使用 LLPlayer 的翻译引擎。",
        ["True for English-only models, in which case the Audio Language setting above is ignored."] = "英语专用模型请设为“是”，此时会忽略上方的音频语言设置。",
        ["WARN: ASR/OCR is running, so not all are saved."] = "警告：语音识别／文字识别正在运行，因此不会保存全部内容。",
        ["Whether to include regional information in the {target_lang} of the prompt as follows."] = "是否在提示词的 {target_lang} 中包含地区信息。",
        ["X1 Click"] = "X1 键单击",
        ["X2 Click"] = "X2 键单击",
        ["You can change the priority of the whisper process. If playback is affected, you can lower the priority."] = "可以调整 Whisper 进程优先级。若影响播放，请降低优先级。",
        ["You can copy debugging commands to the clipboard, which can then be executed in PowerShell by pasting."] = "可将调试命令复制到剪贴板，再粘贴到 PowerShell 中执行。",
        ["You can limit the number of characters per subtitle. If the default subtitle is too long, you can adjust it by specifying the number of characters."] = "可限制每条字幕的字符数。默认字幕过长时，可通过指定字符数调整。",
        ["You may be able to customize the output. For example, you can control whether the output is in Simplified or Traditional Chinese."] = "可自定义输出，例如控制输出为简体中文或繁体中文。",
        ["English"] = "英语",
        ["Simplified Chinese"] = "简体中文",
        ["Restart the application after saving to apply the interface language."] = "保存后请重启应用以应用界面语言。",
        ["Choose the language used by menus, settings, and dialog text."] = "选择菜单、设置和对话框使用的界面语言。",
        ["Required to restart to apply changes"] = "需要重启后才能应用更改",
        ["Writes to the config file and closes the dialog."] = "写入配置文件并关闭此窗口。",
    };

    public static UiLanguage StartupLanguage { get; } = ReadStartupLanguage();

    public static void Initialize()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        _language = StartupLanguage;
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnElementLoaded));
        // 按钮和画面各自创建右键菜单，统一在弹出时覆盖独立的菜单树。
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler(OnContextMenuOpened), handledEventsToo: true);
        // 绑定生成的提示内容可能晚于 Loaded，在实际弹出时补齐翻译。
        EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler(OnToolTipOpened), handledEventsToo: true);
    }

    public static CultureInfo GetCulture() => _language == UiLanguage.ChineseSimplified
        ? CultureInfo.GetCultureInfo("zh-CN")
        : CultureInfo.GetCultureInfo("en-US");

    private static void OnToolTipOpened(object sender, RoutedEventArgs e)
    {
        if (sender is ToolTip { Content: string text } tooltip)
            tooltip.Content = TranslateText(text);
    }

    private static UiLanguage ReadStartupLanguage()
    {
        try
        {
            if (!File.Exists(App.AppConfigPath))
            {
                return UiLanguage.English;
            }

            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(App.AppConfigPath));
            if (document.RootElement.TryGetProperty(nameof(AppConfig.UiLanguage), out JsonElement value) &&
                Enum.TryParse(value.GetString(), ignoreCase: true, out UiLanguage language))
            {
                return language;
            }
        }
        catch (Exception)
        {
            // 配置读取失败时沿用英文，避免影响应用启动。
        }

        return UiLanguage.English;
    }

    private static void OnElementLoaded(object sender, RoutedEventArgs e)
    {
        if (_language != UiLanguage.ChineseSimplified || sender is not FrameworkElement element)
        {
            return;
        }

        TranslateElement(element);
    }

    private static void OnContextMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is ContextMenu menu)
        {
            ApplyTo(menu);
        }
    }

    /// <summary>
    /// 显式翻译一棵已创建的控件树，用于动态切换的设置页面。
    /// </summary>
    public static void ApplyTo(DependencyObject root)
    {
        if (_language != UiLanguage.ChineseSimplified)
        {
            return;
        }

        TranslateTree(root);
    }

    private static void TranslateTree(DependencyObject current)
    {
        if (current is FrameworkElement element)
        {
            TranslateElement(element);
        }

        // ContextMenu 的子菜单项属于逻辑项集合，补充遍历以覆盖尚未展开的子菜单。
        if (current is ItemsControl itemsControl)
        {
            foreach (object item in itemsControl.Items)
            {
                if (item is DependencyObject child)
                {
                    TranslateTree(child);
                }
            }
        }

        int childCount = VisualTreeHelper.GetChildrenCount(current);
        for (int index = 0; index < childCount; index++)
        {
            TranslateTree(VisualTreeHelper.GetChild(current, index));
        }
    }

    private static void TranslateElement(FrameworkElement element)
    {
        if (!BindingOperations.IsDataBound(element, HintAssist.HintProperty) && HintAssist.GetHint(element) is string hint)
            HintAssist.SetHint(element, Translate(hint));

        if (element is Window window && !BindingOperations.IsDataBound(window, Window.TitleProperty))
        {
            window.Title = Translate(window.Title);
        }

        if (element is TextBlock textBlock && !BindingOperations.IsDataBound(textBlock, TextBlock.TextProperty))
        {
            // TextBlock 中含图标时，文字会被解析为 Run，直接设置 Text 会丢失图标。
            if (textBlock.Inlines.Count == 0)
            {
                textBlock.Text = Translate(textBlock.Text);
            }
            else
            {
                var runs = new List<Run>();
                foreach (Inline inline in textBlock.Inlines)
                {
                    if (inline is Run run)
                    {
                        runs.Add(run);
                    }
                }

                foreach (Run run in runs)
                {
                    run.Text = Translate(run.Text.Trim());
                }
            }
        }

        if (element is ContentControl contentControl && contentControl.Content is string content &&
            !BindingOperations.IsDataBound(contentControl, ContentControl.ContentProperty))
        {
            contentControl.Content = Translate(content);
        }

        if (element is HeaderedContentControl headeredContent && headeredContent.Header is string header &&
            !BindingOperations.IsDataBound(headeredContent, HeaderedContentControl.HeaderProperty))
        {
            headeredContent.Header = Translate(header);
        }

        if (element is HeaderedItemsControl headeredItems && headeredItems.Header is string itemsHeader &&
            !BindingOperations.IsDataBound(headeredItems, HeaderedItemsControl.HeaderProperty))
        {
            headeredItems.Header = Translate(itemsHeader);
        }

        if (element is HeaderedContentControl headeredContentFormat &&
            !BindingOperations.IsDataBound(headeredContentFormat, HeaderedContentControl.HeaderStringFormatProperty) &&
            !string.IsNullOrEmpty(headeredContentFormat.HeaderStringFormat))
        {
            headeredContentFormat.HeaderStringFormat = Translate(headeredContentFormat.HeaderStringFormat);
        }

        if (element is HeaderedItemsControl headeredItemsFormat &&
            !BindingOperations.IsDataBound(headeredItemsFormat, HeaderedItemsControl.HeaderStringFormatProperty) &&
            !string.IsNullOrEmpty(headeredItemsFormat.HeaderStringFormat))
        {
            headeredItemsFormat.HeaderStringFormat = Translate(headeredItemsFormat.HeaderStringFormat);
        }

        object toolTip = ToolTipService.GetToolTip(element);
        if (toolTip is string text)
        {
            ToolTipService.SetToolTip(element, Translate(text));
        }
        else if (toolTip is ToolTip { Content: string toolTipContent } materialToolTip)
        {
            // Material Design 会将附加的 ToolTip 字符串包装成 ToolTip 对象。
            materialToolTip.Content = Translate(toolTipContent);
        }

        if (element is ListView { View: GridView gridView })
        {
            foreach (GridViewColumn column in gridView.Columns)
            {
                if (column.Header is string columnHeader)
                {
                    column.Header = Translate(columnHeader);
                }
            }
        }
    }

    /// <summary>
    /// 为动态生成的界面文字提供与 XAML 相同的翻译入口。
    /// </summary>
    public static string TranslateText(string text) => _language == UiLanguage.ChineseSimplified ? Translate(text) : text;

    private static string Translate(string text) => Chinese.TryGetValue(text, out string? translation) ? translation : text;
}
