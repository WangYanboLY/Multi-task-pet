# Agent Pet

一个运行在 Mac 和 Windows 桌面上的悬浮小桌宠。鼠标移入桌宠时，展开任务面板，查看 GPT 与 Claude 的对话族、待处理事项和新回答，也可以随手保存想法。

<img src="https://raw.githubusercontent.com/WangYanboLY/Multi-task-pet/main/assets/AgentPetIcon.png" width="128" alt="Agent Pet">

![简笔彩铅选宠页](https://raw.githubusercontent.com/WangYanboLY/Multi-task-pet/main/assets/themes.png)

## Windows 版

支持 Windows 10（1903 或更新）和 Windows 11，x64 与 ARM。下载、安装、数据位置，以及和 Mac 版的差别，见 [windows/README.md](https://github.com/WangYanboLY/Multi-task-pet/blob/main/windows/README.md)。

## 启动 Mac 版

需要 macOS 13 或更新版本、Command Line Tools 中的 Swift 编译器和系统自带的 Python 3；不需要 API 密钥。任务主题的本机模型概括另需 macOS 26 或更新版本，并取决于系统模型是否可用。

在仓库根目录执行：

```sh
cd native
./build.sh
open "$HOME/Applications/Agent Pet.app"
```

启动后桌宠显示在屏幕右下角，可拖动；鼠标移入显示面板。面板右上角有刷新、收起和退出按钮。应用退出时会停止它启动的本机收集器。当前版本不会自动添加开机启动项。

构建脚本默认将应用放到本机 `~/Applications`，避免源码位于 iCloud 同步目录时同步附加信息影响签名校验。可用 `AGENT_PET_OUTPUT_BUNDLE` 指定其他输出位置。

构建完成后脚本会刷新 macOS 的应用登记。若曾从旧版 `native/dist/Agent Pet.app` 启动桌宠，应移走旧包，避免两个相同应用 ID 的版本同时存在，使通知中心可能沿用旧版缺失的图标。

构建时，`native/GenerateIcon.swift` 会生成传统的 `.icns` 图标；应用同时打包由 GitHub macOS 构建生成的 `Assets.car`，供较新的 macOS 使用。构建脚本还会在同一个 `~/Applications` 目录安装 GPT 和 Claude 两个通知辅助应用。三个图标是同一只像素猫，底色不同：应用是紫色，GPT 是绿色，Claude 是橘色；Codex 与 ChatGPT 属于 GPT，Claude 桌面、网页及 Claude Code 属于 Claude。两个辅助应用不显示在 Dock。

桌宠头顶的三个计数圈与面板按钮从左到右一一对应。OTTO 采用黑白配色，有未读时中间的圆圈显示为黑底白字。其他主题用绿色、黄色和红色区分状态。

- 左侧“进行中”显示正在运行的对话（`working`）。
- 中间“新回答”显示做完了、你还没看过的结果。
- 右侧“需要处理”显示停下来等你的对话，例如等你批准、问了你问题、出错或额度用完。

鼠标移到哪个圆圈，面板就打开哪一栏；面板里 GPT 与 Claude 两栏的数字相加，等于圆圈上的数字。一条对话只会在一栏里，后两栏的每条都写明为什么要你看。

右键点桌宠或点击任务面板顶端的空白或装饰，可以切换主题和角色。五个内置主题共有 44 只桌宠，其中像素 24 只，线条和简笔彩铅各 9 只，奶龙和 OTTO 各 1 只。每个主题都会记住上次选的角色。奶龙和 OTTO 还会分别记住你在选宠页点选的常态。任务提醒会暂时覆盖常态，结束后按当前任务恢复。

### 奶龙任务图

每次收到新回答，奶蛙会捧腹大笑 3 秒。期间再收到回答就重新计时，提前读完全部回答就停止。未读数量仍显示在黄色圆圈里。重启或切换主题时，旧回答不会再次触发动画。

| 任务状态 | 显示图片 |
| --- | --- |
| 刚收到新回答 | 捧腹大笑的奶蛙 |
| 有任务需要处理，即使另有任务在运行 | 奶龙举起双爪 |
| 有任务进行中 | 手选的常态，默认敲键盘 |
| 没有进行中和需要处理的任务 | 选定的常态，默认是每隔 5 秒轻颤一下的绿眼奶蛋 |

打开面板不会重新计时。点选宠页里的任意一张奶龙图片，即使已有任务在运行，也能立即切换常态。新回答和待处理提醒结束后会回到这张图。右键点任意一张奶龙图片，选择「恢复自动切换」，就能让它工作时敲键盘、空闲时变成奶蛋。开启 Mac 的「减少动态效果」或关闭 Windows 动画效果时，桌宠和选宠页都显示静图。

三张静图和三张 GIF 随 Mac 和 Windows 版一起提供，右键选择「奶龙」就能用，不用另外下载，也不联网。来源和校验值记在 `skins/nai/sources.json`，权利说明见 `skins/nai/NOTICE.txt`。

旧的「奶龙」自定义主题如果只含「原版奶龙」「哈哈大笑的奶龙」「奶蛋」三个目录，会自动合并为这一项，原文件保留。其他自选图片照常显示。

### OTTO

在 OTTO 选宠页点一张图即可设为常态。默认播放「说的道理」，也可以选吹唢呐、滚木或栗子头。右键点任意一张 OTTO 图片，选择「恢复自动切换」，即可恢复默认的「说的道理」。奶龙的选择不受影响。收到一批新回答时，电棍吹唢呐的画面会显示 3 秒，响三声。随后若有待处理任务，就显示滚木，否则回到选定的常态。进行中的任务和旧未读不会覆盖常态。手动选图不出声。

3 秒内又来新回答会重新计时，全部读完则提前结束画面提示。启动应用、切换主题和打开选宠页不会为旧回答补播。把吹唢呐设为常态后，也只在新回答到达时播放音效。减少动态效果时用静图代替 GIF。声音和图片随应用提供，来源和校验值见 `skins/otto/sources.json`。

### 其他图片主题

换宠物时，选宠页和任务面板的窗框会一起换色。像素主题保留阶梯外框和向右下方偏移的实色投影。24 只宠物各有一枚小图章，橘猫配小鱼，黑猫配月牙。线条主题的框顶会露出兔耳、猫耳或水母的小触手。简笔彩铅保留波浪纸边和折角，铅笔会画出企鹅的雪花、水豚的橘子等小图案。

奶龙保留奶黄色圆顶，自选图片保留小店窗框。OTTO 的选宠页和面板采用黑白配色，四张图片保留原色。Mac 和 Windows 共用 `skins/frames.json` 里的窗框配色和像素图章。

要用自己的图片做主题，把透明底 PNG 放进 `~/.agent-pet/skins/<主题>/<桌宠>/`，每只至少一张 `idle.png`，可选 `blink.png`、`sleep.png`、`hop.png`，脚贴图片底边。放好后右键打开面板就能看到。

普通主题的桌宠会呼吸和眨眼：有对话在跑时呼吸变快，来了新回答会跳两下，连续 20 秒没有对话在跑就睡着，鼠标移上去会醒。系统打开“减弱动态效果”时保持静止。

选定圆圈后，再在 `GPT` 和 `Claude` 之间切换；选的那一栏是空的时会自动换到有内容的一栏。`GPT` 汇集 Codex 与 ChatGPT；`Claude` 汇集 Claude Code、Claude 桌面聊天与 Claude 网页。每条直接显示对话标题，下面是项目名和更新时间；没有选文件夹就开始的对话没有项目名。点一条就打开对话。

“全部”列出本机知道的所有对话，按日期分组，可按标题或项目搜索：Codex 未归档的顶层对话、Claude Code 桌面版与命令行会话，以及浏览器伴侣报告过的 ChatGPT 和 Claude 网页对话。子 agent 和 Codex 的自动审查不算对话。列表只含标题、文件夹、时间和链接，不读取正文，保存在 `~/.agent-pet/conversations.json`。

有可用概括时，每条对话优先显示简短的任务主题，原标题在鼠标悬停时显示。没有概括时仍显示原标题。

## 覆盖范围

| 来源 | 当前可显示的内容 | 边界 |
| --- | --- | --- |
| Codex 桌面任务 | 最近活动的顶层任务、回合运行状态、项目分组 | 读取本机 Codex 数据库；排除子 agent 和自动审查，保留运行中和需要你看的顶层任务，以及近 24 小时最多 8 条其他顶层记录。无标题的顶层任务仍会显示。旧的残留 `inProgress` 会被时间阈值排除。本轮结束不表示整个目标完成。 |
| Claude Code CLI 与 Claude 桌面 Code | 顶层会话的进程、`busy/idle/waiting` 状态、顶层回答结束记录、桌面 Code 标题、桌面版记下的已看和待办标记，以及明确的 Task 清单进度 | 可从桌宠跳转到能确认内部会话 ID 的 Claude 桌面 Code 对话；此入口依赖 Claude 当前的本机路由，版本更新后需复核。CLI 任务没有稳定的原终端窗口入口；状态文件滞后时，用顶层回答结束记录补充判断。子 agent 不单独列出。 |
| ChatGPT 与 Claude 网页聊天 | 安装浏览器伴侣后，已打开的 Chrome/Edge 对话标签的标题、链接和可观察状态 | 只覆盖打开的标签。页面改版或浏览器后台节流可能使状态变成未知。 |
| Claude 桌面普通聊天 | 当前侧栏可见的标题、项目分组、运行及待输入标记 | 需授予 Agent Pet macOS 辅助功能权限。当前打开的聊天和明确运行或待输入的聊天可进入相应列表；旧聊天不会仅因侧栏可见就变成活跃。侧栏未显示或 Claude 处于 Code 模式时暂不可见；无稳定会话 ID 的条目无法可靠跳转或跨次识别。侧栏状态不足以确认新回答，暂不产生完成提醒。 |
| 普通 ChatGPT 桌面聊天 | 暂无实时状态接入 | 目前找到的本机缓存不能可靠反映当前运行状态；这些聊天不会被伪装成自动追踪。 |

浏览器伴侣安装方法见 `browser-extension/README.md`。安装时在 Chrome 的 `chrome://extensions` 或 Edge 的 `edge://extensions` 开启开发者模式，选择“加载已解压的扩展程序”，然后选择本项目的 `browser-extension` 文件夹。桌宠运行时，扩展会向本机 `127.0.0.1:56987` 发送已打开对话的观察结果。

## 本机任务主题概括

在 macOS 26 或更新版本上，桌宠使用 Apple Foundation Models 为对话生成简短中文主题，例如区分同一项目中的软件开发、数据处理和实验任务。每次使用前会检查系统语言模型及中文区域设置是否可用；模型不可用、生成失败或信息不足时，界面回退到原始对话标题。桌宠本体仍支持 macOS 13 或更新版本。这项功能不需要 Ollama，也不调用 TypeSafe Jev API 或其他云端模型接口。

Codex 与 Claude Code 的顶层对话会从本机记录中提取首条及近期用户请求的有限片段，连同原标题和任务族名称交给本机模型。片段只在采集器和本机模型进程的内存中使用，不写入 Agent Pet 的任务汇总或主题缓存，也不发送到网络。主题生成在后台异步执行，不阻塞任务状态刷新；输入内容不变时复用缓存，不会因每三秒一次的状态刷新而重复生成。`~/.agent-pet/topic-labels.json` 保存任务 ID、输入内容的哈希、短标签及缓存时间；`tasks.json` 只加入可选的短标签，不包含用于概括的请求片段。

网页对话目前只有浏览器伴侣提供的标题可供概括；浏览器伴侣仍不读取消息正文。是否扩大网页内容采集范围有待单独确认。标题过于笼统的网页对话可能无法得到有用的概括，此时仍显示原标题。主题概括只影响文字展示，不改变运行中、需要处理、未读提醒或任务族计数。

## 哪些对话要你看

采集器只在本机按规则判断，不调用模型，也不通读对话。它读的是 Codex 和 Claude 桌面版自己记下的标记：对话是谁发起的、上一个回答之后你有没有点开过、你有没有接着聊、有没有报错、是不是在等你。唯一会看的正文，是 Codex 最后一个回答结尾的那句问话。规则写在 `collector/triage.py`，各平台共用。

| 情况 | 栏目 | 多久后退出 |
| --- | --- | --- |
| 停在权限批准或提问上 | 需要处理 | 你回应之后 |
| 出错或额度用完、应用记下了要你做的事 | 需要处理 | 你回复之后，或 7 天 |
| 回答以问句结尾、没做完就停了 | 需要处理 | 你点开之后，或 7 天 |
| 其他还没点开的结果 | 新回答 | 你点开之后，或 2 天 |

这些都不算，也不发通知：子 agent 和自动审查、定时任务、由别的对话创建的 Codex 线程、由项目远程启动的 Claude 会话、归档的对话。想找它们可以用“全部”；子 agent、自动审查和已归档的除外。

Claude 桌面版在你切进或切走一条对话时才记下“看过”。正盯着看的那条刚答完时会先算作新回答，切走后自动消掉。命令行会话没有“看过”的记录，需要在桌宠里勾掉。

勾选“进行中”或“需要处理”里的一条，会把它移到可折叠的“已处理”；取消勾选即可恢复。勾选“新回答”里的一条表示已经看过，也可以整栏“全部已读”。之后状态变化或来了新回答，会自动恢复显示。

来了新的一条时，普通主题的桌宠会跳两下。应用会发送 macOS 本地通知，写明标题和原因；启动时已有的不会补发。GPT 和 Claude 的通知各自需要一次系统授权，授权提示会显示为「Agent Pet · GPT」或「Agent Pet · Claude」。点击通知会打开对应的对话。没收到通知时，运行 `"$HOME/Applications/Agent Pet Claude Notifications.app/Contents/MacOS/SourceNotificationHelper" --authorization`（GPT 同理）可以看到系统是否允许。

网页对话的“更新时间”是浏览器伴侣最近观察到该标签页的时间，不是最后一条消息的发送时间。

若 Claude Code 在当前会话使用了明确的 Task 清单，收集器从 `TaskCreate` 与 `TaskUpdate` 记录计算已完成项/总项；清单长时间没有更新后不再显示这个数字。其他会话没有可信的分母时只显示状态，不生成百分比。

## 随手想法与本地数据

点输入框旁的箭头，想法只会保存到本机，不会发送给 GPT 或 Claude。滚到任务列表底部，展开「随手想法」即可查看最近 20 条。Mac 默认保存在 `~/.agent-pet/thoughts.jsonl`，Windows 默认保存在 `%USERPROFILE%\.agent-pet\thoughts.jsonl`。

收集器只读本机 Codex/Claude Code 的任务数据；为提取 `TaskCreate` 与 `TaskUpdate` 的完成数并生成本机主题概括，它会扫描相关记录及 Claude Code 的 transcript JSONL，其中可能包含消息正文。写入 Agent Pet 汇总文件的只有标题、标记和原因；原因里可能有应用记下的待办，或 Codex 回答结尾的那句问话。这些都不发送到网络。浏览器伴侣只发送对话 ID、标题、无查询参数的网址、可见状态、观察时间、回答完成标记和是否看过，不发送消息正文。HTTP 接收器只绑定 `127.0.0.1`，且只接受浏览器扩展来源。项目不会修改 Codex 或 Claude 的设置，也不会安装 Hooks。

本机数据保存在 `~/.agent-pet`：任务汇总为 `tasks.json`，主题缓存为 `topic-labels.json`，手动处理记录为 `resolved-tasks.json`，随手想法为 `thoughts.jsonl`。目录权限为 `0700`，这些文件权限为 `0600`，仅供当前用户访问。勾过的新回答和选好的皮肤保存在应用的偏好设置里。

如需删除，退出桌宠，移除浏览器扩展，再删除 `~/Applications/Agent Pet.app` 和 `~/.agent-pet`。源码仍保留在本项目中。

## 开发验证

```sh
python3 -m unittest discover -s collector -p 'test_*.py' -v
python3 collector/collector.py --once
```

Codex 和 Claude 的本地文件格式是应用内部实现，升级后可能变化。当前采集器遇到读库或文件错误时会跳过该来源；界面在采集快照过期时给出提示。

共用的图片主题在 `skins`：`skins.json` 列出主题、配色和桌宠，`<主题>/<桌宠>/` 里存放各自的图片或 GIF。`skins/cut_sheets.py` 按坐标从原画切出这些图，需要 numpy、scipy 和 Pillow。

## 致谢

感谢以下创作者和项目提供的静图和动图，素材按原样随应用附带。图片和角色的权利归各自权利人所有，本项目的 MIT 许可仅适用于项目代码，不为这些图片授权。本项目与相关权利人及 OpenAI 无隶属或赞助关系。请查阅[上游的素材使用说明](https://github.com/Tomorins/nailong-codex-pet/blob/53c3d4040376864e9a3a8b58d0686ecd627716f4/ASSET-USAGE.md)。

- [奶龙敲键盘 · Nailoong official / GIPHY](https://giphy.com/stickers/transparent-74A4AsZkh02DYeE0Gv)
- [奶龙举双爪 · Nailoong official / GIPHY](https://giphy.com/stickers/transparent-j88ESnEBlgrvdwFkZz)
- [奶龙站姿 · Forktomorrow/nailong-image-transform-skill](https://github.com/Forktomorrow/nailong-image-transform-skill/blob/90b31c7cec22a13646db5044931467c62046cfd2/docs/assets/nailong-ui/stand.png)
- [捧腹大笑动图 · lyhkevin/Codex_pet_naiwa](https://github.com/lyhkevin/Codex_pet_naiwa/blob/aa6dc78ab2c623d28274b232101cc1270e928204/gifs/extras/belly-laugh-full.gif)
- [捧腹奶蛙静图 · Tomorins/nailong-codex-pet](https://github.com/Tomorins/nailong-codex-pet/blob/53c3d4040376864e9a3a8b58d0686ecd627716f4/assets/nailong/previews-final/04-waving-laugh.png)
- [绿眼奶蛋 · PytaT5x/nailong_pictures](https://github.com/PytaT5x/nailong_pictures/blob/5d79f482e1f16ea039eed3604b86efeec43e9098/assets/%E5%A5%B6%E8%9B%8B/%E5%9B%BE%E7%89%87/%E6%8A%A0%E5%9B%BE%E7%89%88.png)

感谢以下 OTTO 图片和动图的提供者。电棍吹唢呐静图采用 [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/)。其余素材的来源说明见 `skins/otto/NOTICE.txt`。

- [电棍吹唢呐 · CandaceZcc](https://github.com/CandaceZcc/otto-pet/blob/89c4fdeccf3984c67766e882b1943945bc0a2270/pet-build/frames/idle/03.png)
- [滚木 · OTTO Wiki · 棍牧典](https://wiki.ottohub.cn/index.php?title=File:%E6%A3%8D%E6%AF%8D.png)
- [说的道理 · Kisechan](https://github.com/Kisechan/Shuodedaoli-Deskpet/blob/897a660289534916f1fe8b79f57f25502c883501/renderer/public/pets/%E8%AF%B4%E7%9A%84%E9%81%93%E7%90%86.gif)
- [说的道理静图 · Derpyu520](https://github.com/Derpyu520/ottopet/blob/c00306cc020e27dec1ee608696432d359ca74e91/%E8%AF%B4%E7%9A%84%E9%81%93%E7%90%86%E9%9D%99%E6%80%81%E5%9B%BE%E7%89%87.png)
- [栗子头 · OTTO Wiki · 一华个](https://wiki.ottohub.cn/index.php?title=File:%E6%A0%97%E5%AD%90%E5%A4%B4.png)

也感谢这些社区桌宠项目。

- [timerring/codex-pet-naiwa](https://github.com/timerring/codex-pet-naiwa)
- [Nitrogen216/awesome_pets](https://github.com/Nitrogen216/awesome_pets)
- [LynnShaw/naiwa-pet](https://github.com/LynnShaw/naiwa-pet)
- [erich207/nailong-codex-pet](https://github.com/erich207/nailong-codex-pet)
- [sandytruant/codex-pet-naiwa](https://github.com/sandytruant/codex-pet-naiwa)

## 许可证

MIT，见仓库根目录的 `LICENSE`。第三方图片除外，见 `skins/nai/NOTICE.txt` 和 `skins/otto/NOTICE.txt`。
