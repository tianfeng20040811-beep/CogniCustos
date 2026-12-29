# 升级路径：数据与配置怎么跨版本保留

> **状态：已实现，随 v1.0.5 发布。**

## 1. 以前为什么每次更新都要重配

数据目录曾经跟着**程序**走：

```csharp
// 1.0.4 及更早
root ??= Path.Combine(AppContext.BaseDirectory, "data");   // 解压到哪，数据就在哪
```

每次升级都是「解压到新文件夹 → 全新的空 `data`」，于是设置、数据库、门户登录态全部从零开始。丢的不只是配置：

```
data/state/cognicustos.db     任务、日程、待确认、知识库、门户事件
data/state/settings.json      所有设置
data/state/portal-cookies.bin 门户登录态
data/sandbox  data/raw        沙箱与原始区
```

## 2. 现在的布局

```
程序：  任意目录（可以解压到新文件夹，互不影响，可多版本共存）
数据：  %LOCALAPPDATA%\CogniCustos\        ← 固定，与程序位置无关
          state\cognicustos.db
          state\settings.json               ← 带 SchemaVersion
          state\portal-cookies.bin
          sandbox\  raw\
          migrated-from.txt                 ← 只在该目录由旧位置迁移而来时存在
覆盖：  --root <dir>  或  COGNICUSTOS_HOME=<dir>   （测试/便携用，见 §4）
```

实现是 `CogniCustos.Core/DataHome.cs`，两个入口（Sample 的 `AppRuntime.Home`、Desktop 的 `MainWindow`）都改用它。

## 3. 首次启动的迁移

条件（全部满足才迁）：

1. 新位置**还没有数据**（没有 `state/`、没有 `settings.json`、没有数据库）；
2. 能找到旧数据：程序旁边有 `data`，**或相邻目录里有旧版本**（例如 `…\CogniCustos-ver1.0.4_261201-win-x64\data`，
   目录名必须含 `CogniCustos`），且里面有数据（`state/settings.json` 或 `state/cognicustos.db`）；
   多个候选时取**最近修改**的那个；
3. 显式指定了 home（`--root` / `COGNICUSTOS_HOME`）时**不迁移**——那是用户自己的选择。

行为：

- **复制**而不是移动：原目录完整保留，迁移失败也不会丢东西；
- 成功后在新目录写 `migrated-from.txt`（时间 + 来源路径），方便排查；
- 第二次启动不会再迁（新位置已有数据）；
- 复制失败：保留旧目录不动，把原因写进日志（`[data] ...`），程序用空的新目录启动。

## 4. 配置文件怎么保证兼容

`settings.json` 现在带一个版本号：

```json
{
  "SchemaVersion": 1,
  "PortalSeedUrl": "https://elearning.usm.my/sidang2627/my/",
  "…": "…"
}
```

规则（`CogniCustos.Core/SettingsAndReminders.cs`）：

| 情况 | 行为 |
|---|---|
| 旧文件没有 `SchemaVersion` | 视为 0，按迁移链升到当前版本，**已有的值原样保留** |
| 新版本**新增**字段 | 旧文件缺这个键 → 用默认值，不需要任何代码 |
| 旧版本读**新**文件 | 不认识的键被 `JsonExtensionData` 原样保留，保存时写回，不会抹掉 |
| 字段**改名/改类型** | 在 `SettingsMigrations.Apply` 里加一步（见 §5） |
| 文件损坏 | 备份为 `settings.broken-<时间>.json` 后从默认值启动，**不再静默丢弃** |

## 5. 以后怎么加/改设置

**新增一个设置项**（最常见）：

1. 在 `AppSettings` 里加属性并给默认值；
2. 完。旧配置文件自动用默认值，不需要改版本号、不需要迁移。

**改名或改语义**：

1. `SettingsStore.CurrentVersion` +1（比如 2）；
2. 在 `SettingsMigrations.Apply` 里加：

```csharp
if (version < 2) settings = settings with { NewName = settings.OldName };
```

3. `SettingsMigrations` 里加一条自检：旧文件（v1，含 `OldName`）读出来应是 `NewName`。

**永远不要**：删掉一个仍在使用的键、复用旧键名表示新含义（旧配置会被误解）。

## 6. 自检覆盖

`CogniCustos.Selftest` 里有四条：

- 旧数据目录被复制一次到固定位置（第二次不重复），标记文件存在；
- 没有版本号的旧配置读入后值不丢、版本被写成当前值；
- 不认识的键经过「读 → 保存」往返后仍在；
- 损坏的配置文件被备份成 `settings.broken-*.json`，程序用默认值启动。

## 6.5 数据目录可以搬到别的盘

设置、提示词、登录档案留在用户目录；大的东西（数据库、知识库、模型、下载的课件）可以放到任意位置：

- 设置 → 存储与数据 → 「数据文件夹」填完整路径（例如 `D:\CogniCustos-data`）或点「选择文件夹…」，再点「应用并复制」；
- 它把现有数据**复制**过去，写进 `settings.json` 的 `DataRoot`；**重启后生效**；
- 原目录保留。想换回来，把路径填回原来的：那里已经有数据，程序会问「改用这个文件夹里的数据？」，答应以后重启就用那份；两份数据不合并（`DataHome.HoldsData` + `UseDataFolder`，12-23 加；以前会说文件夹不是空的，换不回去）；
- `settings.json` 坏了读不出来时，用上次打开程序时留的 `settings.last-good.json`，坏的那份改名留着，开机提示说明；没有那份才用默认设置；
- 同一个设置目录只开一个窗口：再开一次，会把开着的那个带到前面（`OneWindow`）。命令行参数不受影响，设了别的 `COGNICUSTOS_HOME` 也不受影响；
- 没有设置 `DataRoot` 时，数据就在 root 下，与 1.0.5–1.0.9 的行为完全一致（不会突然换库）。

实现：`CogniCustosRuntime.Create(root, dataRoot)` 两个根 + `DataHome.MoveData`。

## 6.6 检查更新（先查，点了才下载；不自动替换）

设置 → 存储与数据 → 「数据文件夹与更新」显示当前版本。版本号只写在 `Directory.Build.props` 的 `<Version>` 一处。

1. 「检查更新」只读 GitHub 最新 release（`releases/latest`），把 tag（`ver1.0.22_261201`）解析成版本号比较，**什么都不下载**；
2. 有新版才出现「下载 1.0.xx（N MB）」。下载时有进度，可以停；下完按 GitHub 给的大小和 SHA-256 核对，不一样就删掉；
3. 解到 `%LOCALAPPDATA%\CogniCustos\updates\<tag>\CogniCustos\`，写 `ready.json`。新包里没有的模型（内置模型、图片识字）从现在的程序旁边带过去；解的时候在 `updates\.new` 里，半截的下次启动时清掉；
4. **不替换**正在运行的程序：Windows 上重命名运行中的 exe、启动新进程、失败回滚，风险高，留到有代码签名后再做。

所以更新是：关掉现在的程序，打开新文件夹里的 `CogniCustos.exe`；数据是独立的，不受影响。

## 6.7 升级数据库以前先留一份

数据库的版本记在 `PRAGMA user_version`。程序打开的文件版本比自己低、里面又有数据时，升级以前先把它拷成
`state\backup\cognicustos-v旧版本号-日期.db`，只留最近两份（`DatabaseBackups`）。

- 拷贝用 SQLite 自己的备份，另一个窗口正在写也不会拷到一半；
- 拷不成（磁盘满）不挡升级：升级步骤在一个事务里，失败了文件还是原样；
- 旧程序打开新数据时照旧拒绝，不改数据；有它能打开的那种备份，就说出日期、文件名和文件夹；
- 「清除读到的邮件和网页原文」「清除读到的门户内容」会把这几份一起删掉，点以前会说。

## 7. 已知限制

- **不迁移** `%LOCALAPPDATA%\CogniCustos\portal-profile`（WebView2 登录档案）：它一直就在固定位置，无需迁移；
- 本地模型镜像同理（`LlamaModelProvider` 一直用 `%LOCALAPPDATA%`）；
- 迁移是**一次性复制**，之后旧数据目录不再同步：确认无误后可以自行删除；
- `settings.json` 里的 `CloudApiKey` 目前仍是明文。可以复用已有的 `ProtectedData`（和门户 Cookie 同一套 DPAPI）加密，属于后续小改进；
- 还没有安装器（MSIX / Inno Setup）。现在靠「数据目录固定」实现升级不丢数据，安装器只是体验更好，不是必需。
