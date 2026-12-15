# 栗子记账 · LiziLedger

Windows 桌面支出账本。按日记账，查看每月花费、消费分类和同名项目排行。无需登录，账本保存在本机。

**[下载 Windows x64 程序](https://github.com/bigger-1/LiziLedger/releases/latest/download/LiziLedger.exe)**　·　[版本记录](CHANGELOG.md)　·　[全部发行版](https://github.com/bigger-1/LiziLedger/releases)

![示例账本的日常记账页面](docs/preview.png)

## 开始使用

1. 在 64 位 Windows 10 或 11 上运行 LiziLedger.exe，需有 .NET Framework 4.8 和 Edge WebView2 运行时。程序未做代码签名，可用发行页的 SHA-256 核对下载文件。
2. 输入项目和金额，按回车保存。分类由本地关键词与同名项目历史推断，可手动调整。记账单位为人民币，金额以整数分保存。
3. 选择「数据管理 → 添加或更新开始菜单快捷方式」，会把程序复制到当前用户的固定目录。之后可从开始菜单搜索「栗子记账」，右键尝试固定到任务栏。也可运行 `LiziLedger.exe --install` 仅安装快捷方式和程序，不启动账本。
4. 以后升级请先备份并关闭旧程序，再运行新版并更新快捷方式。卸载时可移除开始菜单快捷方式和 `%LOCALAPPDATA%\Programs\LiziLedger` 下的程序。另存的个人数据不会随之删除。

## 导入备忘录

在「数据管理 → 导入手机备忘录」粘贴原文或打开 UTF-8 文本文件。例如

```text
5月6日：
午餐：12.5元
晚餐：24元
5月7日：
公交：2元
```

无年份时默认使用所选年份，跨年请写明年份。核对未识别的内容和分类，确认后追加所选支出。日期、用途和金额相同的记录默认跳过，可手动勾选。导入前按原账本生成本地快照。每批最多 5000 行、5000 笔、30 万字。

## 分析支出

在月历中点日期补记或查看明细。消费分析按分类汇总，点击「餐饮」可展开早中晚餐等项目，也能切换到按项目排行。

![示例数据的消费分析](docs/analysis.png)

## 数据位置和升级

- 主数据库默认为 `%LOCALAPPDATA%\LiziLedger\data\ledger.sqlite3`。当前路径记录在 `%LOCALAPPDATA%\LiziLedger\storage-v2.json` 中。可在「数据管理」打开文件夹。
- 1.x 用户首次启动 2.0 时，程序读取原目录的 ledger.json，保留原件和迁移快照，用事务生成数据库，逐笔回读比对后才启用。若旧文件无效，将中止迁移。**迁移后应只用 2.0 或更高版本记账**，旧版与新版的后续修改不会互相同步。
- 「更改位置」复制并校验当前账本，保留原数据库。目标目录不能有其他账本。移动后请保持新路径可用，不要手工移动数据库或删除配置。如果磁盘暂时不在线，接回原磁盘再启动。
- 应用使用 Windows 自带的 winsqlite3.dll。每次写入使用 SQLite 事务，按日期和分类建立索引。当前界面仍将整个账本读到内存中，上限 10 万笔，单笔最高 9,999,999.99 元。

## 备份和恢复

- 本地保留上次写入前的 previous.json、按星期轮换的 daily 文件，以及导入、恢复或迁移前的快照。
- 「选择备份目录」可启用自动备份。建议使用另一块物理硬盘。两个盘符可能对应同一块物理硬盘。程序在选定目录创建独立子目录，启用时、启动时及每次保存时更新当天的 JSON 文件。每天保留一份，不自动删除历史文件。备份盘不可用时会显示提示，不影响主账本写入。
- 可随时选择「备份完整账本」保存 JSON。换电脑时用「从备份恢复」选择该文件，确认将替换当前账本。CSV 用于查看和统计，不用于恢复。
- 数据及备份未加密。不要把真实账本、导出的明细、个人截图或密钥提交到 GitHub。程序没有云同步功能。

## 从源码构建

在 Windows x64 和 PowerShell 环境中执行以下命令。请先安装 .NET Framework 4.8 和 [WebView2 运行时](https://developer.microsoft.com/microsoft-edge/webview2/)。首次构建需下载 [Microsoft.Web.WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4402.50)。脚本会验证下载包的 SHA-256。

```powershell
New-Item -ItemType Directory -Force .build
Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4402.50/microsoft.web.webview2.1.0.4402.50.nupkg' -OutFile .build\sdk.zip
.\build.ps1 -Test
.\build.ps1
```

编译产物为 `dist\LiziLedger.exe`。测试程序只在 .build 中的独立目录运行，使用模拟账单。主程序使用 C# WinForms 和 WebView2。Main.cs 负责启动和界面通信，Storage.cs 负责 SQLite 和备份，Desktop.cs 负责版本与 Windows 集成，app.html 包含界面和本地分析逻辑。

第三方组件许可见 [WebView2 许可](third-party/LICENSE.txt) 和 [第三方声明](third-party/NOTICE.txt)。程序内也可以通过「数据管理 → 更新说明」查看。

