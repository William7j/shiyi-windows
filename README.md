# 拾义 · Windows 划词阅读

选中一段文字，点「解释」看它在原文中的意思。回答里遇到新词，可以继续划选，读完再沿顶部路径返回。收藏的解释和追问保存在本机。

**[获取 Windows x64 正式版](https://github.com/William7j/shiyi-windows/releases/latest)**　·　[1.2.0 使用与升级说明](docs/发布说明-1.2.0.md)　·　[Apache-2.0](LICENSE)

![划选协方差，检查相邻段落，切换直接发送并查看解释](ui/guide/01-explain.gif)

## 开始使用

1. 优先运行 Windows x64 安装包，从开始菜单打开 **拾义**。也可以完整解压便携包，双击 **拾义.exe**。首启有六段可暂停和拖动的 GIF 教程。选「试试离线练习」即可体验，无需密钥。
2. 在「设置 → 模型连接」选择 DeepSeek、兼容 Chat Completions 的接口或本机模型。保存设置不会调用模型。模型服务商可能按使用量计费。
3. 在网页、笔记或支持取词的编辑区划选文字，松开鼠标即可看到工具条。也可以按 **Ctrl + Alt + J**。取不到选文时可以手动粘贴。
4. 点击「解释」，默认尽量带上所在段落和前后各一段。核对预览后发送。打开 **以后直接发送** 后，从下一次点击学习动作或提交问题起跳过确认。可在回答上方关闭「直接发送」。单纯划词不会请求模型。

实测 Windows 11 x64。需要 [.NET Framework 4.8](https://dotnet.microsoft.com/zh-cn/download/dotnet-framework/net48) 和 [WebView2 Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/)。运行时无需安装浏览器扩展、SuperMemo、Python、Node.js 或本地网页服务器。安装程序和应用程序尚无 Windows Authenticode 签名。

**检查更新**　从 1.2.0 起，打开「设置 → 关于与更新」或托盘菜单可手动检查。自动检查默认开启，成功后 24 小时内不重复，检查会请求 GitHub 正式版信息。只在拾义内提醒，选择「立即更新」才下载对应的包。签名与文件摘要校验通过后，由你选择重启时机。关闭自动检查仍可手动检查。

**取词与隐私**　常规取词使用 Windows 无障碍接口，不模拟复制或自动查看剪贴板。在微信里，拾义优先比对当前消息的文字和高亮位置，自动语境仅限同一条消息。无法定位时，尝试用 Windows 在本机识别鼠标附近的单行高亮文字。识别结果不自动附加聊天语境，首次发送前须核对。程序不保存或上传画面。可在「桌面与应用」关闭微信聊天气泡取词。可识别的密码框、密码管理器和 SuperMemo 默认跳过。

**本机数据**　阅读记录以明文保存在当前用户的数据目录。密钥默认仅在本次运行中使用，选择记住后用当前 Windows 账户加密。打开直接发送前，请确认语境范围和所用的模型服务。已有浏览器扩展时，可把对应浏览器的自动取词交给扩展。

[使用说明](docs/使用说明.md)　·　[兼容性与验收记录](docs/验收记录.md)　·　[产品计划](docs/拾义独立版-Windows产品计划.md)

## 更多动图

[概念关联](ui/guide/02-relate.gif)　·　[在回答中继续划词](ui/guide/03-nested.gif)　·　[收藏与历史续问](ui/guide/04-history.gif)　·　[粘贴解释](ui/guide/05-paste.gif)　·　[连接模型](ui/guide/06-connect.gif)

## 构建

Windows x64、PowerShell 7、带 Roslyn 的 Visual Studio 2022 Build Tools、.NET Framework 4.8、Node.js 22 以上及 npm。构建脚本会查找 Visual Studio 的 C# 编译器，也可以设置 `SHIYI_CSC` 指向 csc.exe。微信本机识别使用 Windows 10/11 自带的 WinRT 元数据，运行时需要相应的 OCR 语言包。桌面组件已在 vendor 固定版本并附许可证，前端包由 package-lock.json 锁定。

```powershell
npm.cmd ci --no-audit --no-fund
npm.cmd test
.\tools\test-native.ps1
.\tools\build.ps1 -Destination "$env:TEMP\Shiyi-UIA-QA\app"
node tools/handbook.mjs "$env:TEMP\Shiyi-UIA-QA\app\ui" "build/拾义新手教程.html"
```

不带 Destination 时生成 `build\app`，请连同其子目录一起使用。若 Windows 无障碍接口返回 E_ACCESSDENIED，可将完整程序复制到当前账户的文档或临时目录再试。推荐用下列命令打包到用户文档目录，并从该目录启动。脚本为本次生成新目录，已有版本请指定另一个空目录。

```powershell
.\tools\release.ps1 -Unsigned -OutputRoot "$env:USERPROFILE\Documents\Shiyi-build\local"
```

打包还需要 NSIS。可设置 SHIYI_NSIS 指向 makensis.exe，并将事先验证的摘要写入 SHIYI_NSIS_SHA256。默认使用固定摘要的本机 NSIS 3.0.4.1 缓存。上例供本地构建使用，不生成签名更新清单。正式构建与隔离升级演练见[发布与验证](docs/发布与验证.md)。

可以带 `--guide`、`--practice`、`--settings`、`--history`、`--paste` 或 `--background` 启动。相同数据目录只运行一个实例，再次启动会唤回主界面。默认数据位于 `%LOCALAPPDATA%\Shiyi\Desktop`。开发时仅给测试子进程传入 `SHIYI_PROFILE` 可使用临时数据，不要把这个变量写入用户或系统环境。

## 维护入口

| 文件 | 职责 |
| --- | --- |
| native/Selection.cs、ChatSelection.cs、ChatHighlight.cs、Windows.cs、Accessible.cs | Windows UIA 文本模式、微信高亮定位与本机识别、窗口归属、编辑和密码检查、IAccessible2 旧版 Chromium 选区定位、屏幕坐标 |
| native/Input.cs、Toolbar.cs | 鼠标手势、全局快捷键、过期检查、不激活工具条及菜单 |
| native/Desktop.cs、ReaderWindow.cs、Shortcut.cs | 单实例、托盘、开机选项、可选桌面快捷方式、窗口停放、受限的本地页面消息 |
| native/Preferences.cs、Library.cs、Model.cs | 原子保存设置、当前账户 DPAPI、Windows SQLite、流式 Chat Completions |
| ui/shared.js、panel.js、relation.js、format.js | 消息范围、阅读路径、追问、候选、Markdown 与 KaTeX |
| ui/options.*、library.*、practice.*、guide.* | 设置、记录、练习及本地 GIF 教程 |
| tools/build-ui.mjs、handbook.mjs | 资源打包和单文件离线手册 |

## 桌面验收

需要可交互的 Windows 会话、Python 3.13、Playwright 和 Pillow。应用与浏览器测试使用各自临时配置，不使用个人密钥。测试会短时切换焦点和鼠标位置，避免同时运行两个桌面套件。Obsidian 夹具在独立的空 vault 与配置中启动，只使用测试笔记。应用位置可通过进程级 `SHIYI_QA_EXE`、`SHIYI_EDGE`、`SHIYI_CHROME`、`SHIYI_OBSIDIAN` 指定。QA 临时配置下的 WebView2 才由测试脚本传入本机调试端口。

```powershell
.\tools\qa-driver.ps1
python -X utf8 tests\guide.py
python -X utf8 tests\direct_send.py
python -X utf8 tests\session_suite.py
python -X utf8 tests\windows_suite.py
python -X utf8 tests\live_selections.py
python -X utf8 tests\export.py
python -X utf8 tests\tray.py
python -X utf8 tests\portable.py
python -X utf8 tests\handbook.py
```

实时用例依赖样机界面布局，特别是记事本字体、Obsidian 窗口和 PDF 缩放。检测窗口和焦点时会验证测试目标。开发时可先用 `tools\test-selection.ps1` 验证取词模块。

## 重录新手教程

常规构建直接使用 ui/guide 里已验证的 GIF 和逐帧时长。更改交互后，在隔离测试环境用新 EXE 重录。录屏只使用虚构学习语料、回环测试服务和示例密钥。需要带 palettegen、paletteuse 的 FFmpeg，必要时设置 `FFMPEG` 为绝对路径。

```powershell
.\tools\build.ps1 -Draft -Destination "$env:TEMP\Shiyi-UIA-QA\app"
python -X utf8 tests\record_guide.py
python -X utf8 tests\encode_guide.py
.\tools\build.ps1 -Destination "$env:TEMP\Shiyi-UIA-QA\app"
python -X utf8 tests\guide.py
```

## 组件来源

- Microsoft.Web.WebView2 1.0.3856.49 的 net462 和 win-x64 运行文件，来自 [NuGet](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.3856.49)。原包 SHA-256 为 `BC0F76EB911B569838DC4AA8F8D325269B966BEDB592863D26211AEF3A099F1A`。
- Interop.UIAutomationClient 10.19041.0 的 net45 程序集，来自 [NuGet](https://www.nuget.org/packages/Interop.UIAutomationClient/10.19041.0)。原包 SHA-256 为 `0D2ED17DB2CB13A262F0580AB992DB87577651C25A9899053DF4114B4D9FF3B1`。
- 原生接口参考 [Microsoft UI Automation](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-obtainingelements) 和 [IAccessibleText](https://accessibility.linuxfoundation.org/a11yspecs/ia2/docs/html/interface_i_accessible_text.html)。
- 前端沿用 KaTeX 0.19.2、Marked 18.4.4、DOMPurify 3.5.2，打包后许可证见 ui/lib。

## 许可

拾义项目代码和配套教程采用 [Apache License 2.0](LICENSE)。第三方组件按其原有许可分发，详见 [NOTICE](NOTICE)、[vendor](vendor) 和程序包的 ui/lib 目录。数学字体附有 [KaTeX 字体许可证](vendor/KaTeX-fonts-LICENSE.txt)。
