# Agent Pet 的 Windows 版

和 Mac 版一样，头顶三个圆圈从左到右依次显示进行中、新回答和需要处理的数量。OTTO 采用黑白配色，有未读时中间的圆圈显示为黑底白字。右键点桌宠可选像素、线条、简笔彩铅、奶龙和 OTTO 五个内置主题。换宠物时，选宠页和任务面板会换上对应的颜色、像素图章、线条表情或彩铅小画。奶龙保留奶黄色圆顶，自选图片保留小店窗框。采集器、待读判断和图片主题两边读的是同一份文件，像素小人直接从 Mac 版的源码里取，所以 Mac 版改了皮肤、配色或判断规则，Windows 版重新构建就跟上。面板的布局和零件是另写的，改了要两边各改一次。

## 安装

需要 Windows 10（1903 或更新）或 Windows 11，64 位，ARM 也可以。用到的 .NET Framework 4.8 系统自带，Python 已经放在程序文件夹里，不用另外安装。

1. 打开 [Windows app 的构建记录](https://github.com/WangYanboLY/Multi-task-pet/actions/workflows/windows.yml?query=branch%3Amain+is%3Asuccess)，点最近一次，在页面底部下载 `Agent-Pet-Windows`。需要登录 GitHub，附件保留 90 天。
2. 解压到一个固定的文件夹，双击 `AgentPet.exe`。
3. 程序没有代码签名，第一次打开时 Windows 可能提示“已保护你的电脑”。点“更多信息”，再点“仍要运行”。

宠物站在屏幕右下角，可以拖动。右键点它，或点任务栏右侧的猫脸图标，可以换主题和桌宠；Windows 11 可能把这个图标收在“^”里。退出按钮在面板和换皮肤窗口的右上角。程序不会自动开机启动。

卸载时先退出，再删掉程序文件夹和 `%USERPROFILE%\.agent-pet`。

## 奶龙和 OTTO

三张静图和三张 GIF 已经在程序文件夹里，右键选择「奶龙」就能用，不用另外下载，也不联网。图片来源见[致谢](https://github.com/WangYanboLY/Multi-task-pet#致谢)，权利说明见程序文件夹里的 `skins\nai\NOTICE.txt`。

奶龙默认在任务进行时敲键盘，空闲时显示轻颤的绿眼奶蛋。在选宠页点任意一张图，进行中和空闲时就都显示这张图。右键点任意一张奶龙图片，选择「恢复自动切换」即可恢复默认行为。有任务需要处理时优先举双爪。新回答会让桌宠笑 3 秒，全部读完可提前结束。打开面板不会重新计时，旧未读只保留计数。关闭 Windows 动画效果时，桌宠和选宠页都显示静图。

在 OTTO 选宠页点一张图即可设为常态。默认播放「说的道理」，也可以选吹唢呐、滚木或栗子头。右键点任意一张 OTTO 图片，选择「恢复自动切换」，即可恢复默认的「说的道理」。奶龙的选择不受影响。收到一批新回答时，电棍吹唢呐的画面会显示 3 秒，响三声。随后若有待处理任务，就显示滚木，否则回到选定的常态。进行中的任务和旧未读不会覆盖常态。手动选图不出声。

## 能看到哪些对话

| 来源 | 读取位置 |
| --- | --- |
| Codex 和 ChatGPT 桌面版 | `%USERPROFILE%\.codex` |
| Claude Code | `%USERPROFILE%\.claude` |
| Claude 桌面版的 Code | `%LOCALAPPDATA%\Claude-Data`；旧版本在 `%LOCALAPPDATA%\Packages\Claude_…` 或 `%APPDATA%\Claude`，取最近用过的那个 |
| ChatGPT 和 Claude 网页 | [浏览器伴侣](https://github.com/WangYanboLY/Multi-task-pet/blob/main/browser-extension/README.md)，和 Mac 版同一个扩展 |

和 Mac 版的差别：

- 看不到 Claude 桌面版的普通聊天。Mac 版靠系统的辅助功能读侧栏，Windows 版还没有做。
- 看不到在 WSL 里运行的 Codex 和 Claude Code。
- 没有本机模型概括，对话显示原标题。采集器因此也不读取提问内容。
- Mac 用的圆体 Windows 没有，图片主题改用微软雅黑。像素主题的中文取自系统宋体自带的 16 点阵字形。
- 新回答和需要处理的事用 Windows 通知提醒，开着“请勿打扰”时看不到。

随手想法只保存在本机的 `thoughts.jsonl` 中。展开任务列表底部的「随手想法」可查看最近 20 条。

数据文件和 Mac 版格式相同，都在 `%USERPROFILE%\.agent-pet`，另有 `look.json` 记住皮肤，`read-answers.json` 记住看过的回答。采集器意外退出时，原因写在 `collector-error.log`，几秒后自动重启。

## 自己构建

装好 [.NET SDK](https://dotnet.microsoft.com/download) 后，在仓库根目录执行：

```powershell
.\windows\build.ps1
```

成品在 `dist\Agent Pet`。脚本会从 python.org 下载官方的免安装 Python 并核对校验值。

| 位置 | 内容 |
| --- | --- |
| `src/PetApp.cs` | 窗口什么时候开、关，放在哪里 |
| `src/Dashboard.cs`、`src/LookPicker.cs` | 面板和换皮肤窗口 |
| `src/Kit.cs`、`src/Shapes.cs` | 按钮、卡片等零件，和各主题的外形（对应 `native/PanelBox.swift`） |
| `src/PetView.cs`、`src/PetArt.cs`、`src/Motion.cs` | 桌面上的宠物、画法和动作 |
| `src/PixelFont.cs` | 点阵字 |
| `src/Tasks.cs`、`src/Overview.cs`、`src/Handled.cs` | 读采集器的结果，三个圆圈的计数，勾掉的对话 |
| `../collector/windows.py` | 采集器在 Windows 上不同的地方 |
| `pixels.py`、`make_icon.py` | 从 Mac 版源码取像素小人和图标 |

每次推送都会在 GitHub 的 Windows 机器上构建，用成品里的 Python 跑采集器测试，把每个窗口按 100%、125%、150%、200% 画成图片检查，再在 x64 和 ARM 两种桌面上用鼠标实际操作一遍。测试用的对话都是编的，由 `tests/demo.py` 生成。
