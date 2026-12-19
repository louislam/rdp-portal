# rdp-portal 优化清单（静态梳理版）

> 范围：UI/交互美化、功能完善两类，逐项给出改动点、理由、优先级、风险。
> 本轮只做代码梳理与方案，**未修改任何代码**。
> 梳理对象：`src/MainForm.cs`（1392 行）及 `MainForm.Designer.cs`/`MainForm.resx`、`src/Profile.cs`、`src/ProfileRepository.cs`、`src/Config.cs`、`src/DatabaseContext.cs`、`src/Mstscpw.cs`、`src/StringUtil.cs`、`src/Logger.cs`、`src/About.*`、`docs/connection-stability-implementation.md`、`todo.md`、`README.md`、`.github/ISSUE_TEMPLATE/*`、`rdp-portal.csproj`、`App.config`、`app.manifest`。

---

## 0. 验证局限（请先读）

| 项 | 说明 |
| --- | --- |
| 无法编译 | 当前环境没有 .NET SDK（`which dotnet` 无输出），且 `net8.0-windows` + WinForms + `RuntimeIdentifier=win-x64` + Fody/Costura + SQLCipher 原生库只能在 Windows 构建。**所有代码结构结论来自静态阅读，未经过编译器校验。** |
| 无法运行 | 没有 Windows 桌面，无法验证 DPI 缩放、锚定布局、TreeView 拖拽/右键、DPAPI、SQLCipher、`mstsc.exe` 实际行为。 |
| 视觉判断受限 | `MainForm.resx` 中的 banner/图标是 base64 二进制资源，未解码目视；视觉结论仅来自 `pictureBox1` 尺寸 628×91 + `SizeMode=Zoom`（`MainForm.Designer.cs:61-71`）。 |
| 推断标记 | 凡标注【推断】的条目，依赖运行时行为，需在 Windows 构建机上用第 7 节清单确认后再动手。 |
| 结论边界 | 本清单不涉及产品方向决策（例如是否放弃便携性、是否引入主密码），这类问题需要团队助理/产品确认。 |

---

## 1. 现状速览

### 1.1 文件职责

| 文件 | 职责 | 观察 |
| --- | --- | --- |
| `src/MainForm.cs` | 全部交互逻辑：树、编辑态、连接、右键菜单、导入导出、自绘对话框 | 单文件 1392 行，UI 构建、业务、IO、HTTP 无关但数据库调用混杂；无分层 |
| `src/MainForm.Designer.cs` | 布局：banner + 左树 + 右表单 + 底部按钮条 | 绝对坐标 + TableLayoutPanel 绝对行高；控件集合与代码里的 handler 不匹配（见 D1） |
| `src/Profile.cs` | 模型 + `.rdp` 文件生成 | 生成逻辑是"读旧文件 → 按前缀删除已知键 → 追加已知键"，隐含保留了未知键 |
| `src/ProfileRepository.cs` | Dapper 存取 | 每个方法 `using var connection = _context.GetConnection();`，而连接是共享单例（见 D5） |
| `src/Config.cs` | 单例配置 + BindingList + Settings 表 | 每次 `Save()` 全表更新；`rdpDir` 用相对路径（见 D4） |
| `src/DatabaseContext.cs` | SQLite(SQLCipher) 建库建表 | 口令硬编码；已建 `ConnectionHistory` 表但无人使用（见 F6） |
| `src/Mstscpw.cs` | DPAPI `CryptProtectData` → `.rdp` 的 `password 51:b:` | 只加密不落库，符合 mstsc 机制 |
| `src/StringUtil.cs` | DES 固定 key/IV 加解密 | 库内密码与 JSON 导出密码的"加密"实际是可逆混淆（见 D6） |
| `src/RdpFile.cs` | 空类（66 字节） | 文档规划的解析/序列化工具**不存在** |
| `src/Logger.cs` | 文件日志 + 1MB 轮转 | `Clear()`/`GetLogPath()` 无 UI 调用 |

### 1.2 关键数据流

```
SQLite(Profiles/Groups/Settings) → ProfileRepository → Config(单例) → MainForm
                                                          ↓
Profile.PrepareRdpFile() → rdp-files/<Name>.rdp → mstsc.exe <file>
```

### 1.3 文档与代码不一致（文档债）

| 文档声明 | 代码实际 |
| --- | --- |
| `docs/connection-stability-implementation.md` 多次标注 RawRdp "已添加/已实现"（含 `groupBoxAdvanced`、`textBoxRawRdp`、Import/Export/Preview 按钮、PR1 已完成） | `Profile` 无 `RawRdp` 字段，`MainForm` 无任何相关控件/handler，`RdpFile.cs` 为空类。**该文档描述的是未落地的设想，不能作为现状依据。** |
| `todo.md` 已勾选"连接前可达性检测/窗口记忆/TreeView 图标/CSV 导出/拖拽/克隆/快捷键" | 与代码一致，属实 |
| `README.md:44` 写 ".NET Framework 4.7.2" | 实际 `net8.0-windows` |
| `App.config:4` 仍声明 `supportedRuntime v4.0 sku=.NETFramework,Version=v4.7.2` | 对 .NET 8 无效，属遗留噪音；`packages.config` 与 `PackageReference` 并存 |
| 团队认知"密码加密（DPAPI）" | 只有写进 `.rdp` 的那份密码走 DPAPI；**库内/导出用的是 DES 硬编码密钥** |

---

## 2. 阻塞性缺陷（先于美化处理）

这些不是"美观"问题，但会决定后续改造的地基是否可靠。按影响排序。

| 编号 | 改动点 | 理由 | 优先级 | 风险/验证 |
| --- | --- | --- | --- | --- |
| D1 | 补回 New / Edit / Delete 的可见入口（`MainForm.Designer.cs` 控件集只有 Connect/Options/Save/Cancel/Import/Export/About/KeepOpening） | `buttonNew_Click`、`buttonEdit_Click`、`buttonDelete_Click`（`MainForm.cs:703/724/729`）是**孤儿 handler，没有控件引用**。当前"新建"只能 Ctrl+N 或右键，"编辑"只能右键，"删除"只能 Delete 键或右键——主流程不可发现 | P0 | 低。改 Designer 需手写布局代码；与 EditMode 显隐逻辑耦合，需同步改 U5 |
| D2 | `EditMode` setter 补 `_editMode = value;`（`MainForm.cs:455-483`） | setter 只切控件可见性，**从未写回字段**，getter 恒为 `false`。后果：Ctrl+S 保存分支永不执行（`:45-52`）；Delete 键判断 `!EditMode` 恒真，编辑中按 Delete 会直接走删除流程（`:61-68`） | P0 | 低但影响面广：修好后 Ctrl+S/Delete 行为会变化，需回归"编辑中删除"路径 |
| D3 | `PopulateTree` 生成"未分组"节点（`:1015`） | 分组渲染用 `(GroupName 为空 ? "Ungrouped" : GroupName) == group.GroupName`，只有当数据库里**恰好存在名为 "Ungrouped" 的组**时，未分组 Profile 才会出现。全新库首次启动（`Profiles.Count==0` → `AddNewProfile()` → 组为空）时树是空的，右侧表单也因选不中节点而锁死（`SelectProfile` 在 `:639` 提前 return）【推断】 | P0 | 中。需先确认线上库里是否总有分组数据；修法是为空 GroupName 建虚拟节点，注意不要与真实同名组冲突 |
| D4 | 统一"便携基准目录"：`Config.rdpDir`（`Config.cs:16`，相对路径，跟随 CWD）改为基于 `AppDomain.CurrentDomain.BaseDirectory` | DB 用 BaseDirectory（`DatabaseContext.cs:15`），`.rdp` 用 CWD。从开始菜单/快捷方式启动且"起始位置"不同时，`rdp-files` 会落到别处，破坏"整个文件夹即备份"的卖点 | P1 | 中。已有用户的旧路径 `.rdp` 需要兼容查找（先找 BaseDirectory，再回落旧相对路径），否则会重复生成文件 |
| D5 | 修正 SQLite 连接生命周期（`ProfileRepository.cs` 全部方法） | 共享连接 `_context.GetConnection()` 被 `using` 包裹，方法结束即 `Dispose`；而 `PRAGMA key`（SQLCipher）只在构造时执行一次。连接被释放/重开后可能丢失密钥或抛"已释放对象"【推断，必须在 Windows 实测】。表现可能是第二次存取就报 `file is not a database` 或偶发失败 | P0 | 高。属数据层地基：改为"每次操作新建连接 + 每次 `PRAGMA key`"，或连接字符串直接带 Password；改动后需用真实库回归增删改查 |
| D6 | 替换 DES 硬编码密钥（`StringUtil.cs:7-8`）与 SQLCipher 硬编码口令（`DatabaseContext.cs:11`） | 密钥在二进制里，任何人可解密 `EncryptedPassword` 与 JSON 导出中的密文；README 宣称"可备份密码"正依赖这一点，等价于明文。属安全债，且越晚改迁移成本越高 | P1 | 高。涉及数据格式与跨机可移植性，**需产品决策**（是否引入主密码/绑定 Windows 账户）。建议先做"新格式写、旧格式读"的兼容层，不一次性切换 |
| D7 | 删除 Profile 后清理选中状态（`:729-751`） | 删除后只 `PopulateTree()`，`selectedProfile` 与右侧字段仍是已删对象，Connect 按钮保持可见；再点 Connect 会为已删条目重建 `.rdp` 并连接 | P1 | 低。同时补"删除后自动选中相邻项" |
| D8 | 同名 Profile 的 `.rdp` 文件冲突（`Profile.cs:90-104`） | `Filename` 仅由 `Name` 派生且只在为空时赋值；保存时不校验重名 → 两个同名条目共用 `rdp-files/<Name>.rdp`，互相覆盖设置。改名也不重命名文件，留下孤儿文件 | P1 | 中。可改为 `Id` + slug 命名（需迁移已有 `Filename`），或保存时强制名称唯一 |
| D9 | 校验与脏标记：保存前校验 Name/Computer 必填、名称唯一、Computer 格式；切换节点/关闭窗口时提示未保存修改 | 现在 `Ctrl+N`、切换分组、关闭窗口都会静默丢弃正在编辑的内容；`textBoxName` 为空也能保存，树里显示 `<New Profile>` | P1 | 中。需要引入 dirty 状态与导航拦截，牵动 `SelectProfile`/`AfterSelect`/`FormClosing` 三处 |
| D10 | 全局异常兜底（`Program.cs:13-17`） | 只 `Application.Run(new MainForm())`，未挂 `Application.ThreadException`/`AppDomain.UnhandledException`；构造函数 catch 后弹 "LOAD ERROR!" 仍继续以半初始化状态运行（`_config = null!`） | P1 | 低。注意 WinForms 里 `ThreadException` 弹窗要避免递归 |

---

## 3. UI / 交互美化清单

| 编号 | 改动点 | 理由 | 优先级 | 风险 |
| --- | --- | --- | --- | --- |
| U1 | 左侧加搜索框（按名称/主机过滤，实时过滤 TreeView 节点） | 条目一多，180px 的树只能靠肉眼找；这是连接管理器最高频的操作 | P1 | 低。过滤时注意保留分组层级、过滤后自动展开、清空恢复原状 |
| U2 | 顶部或左侧加工具栏（新建/编辑/删除/连接/搜索），替代纯右键 | 与 D1 配套；右键菜单承担了全部管理动作，新用户不会去点 | P1 | 低。可用 `ToolStrip` + 图标；需重排 `pictureBox1`/`treeViewProfiles` 的锚定 |
| U3 | 空状态引导：无分组/无条目时在右侧显示说明 + "新建分组""新建连接"按钮 | 配合 D3；现在空库是一片空白，用户不知道下一步 | P1 | 低 |
| U4 | 按钮语义与主次：Connect 作为 `AcceptButton`（回车连接），Save/Cancel 在编辑态出现时保持位置稳定（改 `Enabled` 而非 `Visible`） | 现在 `EditMode` 用 `Visible` 切 Save/Cancel（`:460-461`），按钮区出现/消失造成布局跳动与"少了一个按钮"的错觉 | P2 | 低。改 `Enabled` 后需给禁用态足够对比度 |
| U5 | "Options" 改名并加说明：`Advanced…` / "在 mstsc 中编辑"，加 ToolTip | `buttonMoreOptions_Click`（`:513`）实际是 `mstsc.exe /edit <file>`，用户无法从 "Options" 推断；且新条目 `Filename` 为空时会启动失败 | P2 | 低。需处理未保存条目：先落盘再打开，或禁用并提示 |
| U6 | 密码框加"显示/隐藏"与"清除"按钮 | 只有 `UseSystemPasswordChar=true`（`Designer.cs:221`），输错无法自查；也没有清空手段 | P2 | 低。注意不要引入"复制明文密码"入口 |
| U7 | 名称字段补 Label（"名称"），与右侧其余字段的标签体系对齐 | `textBoxName`（`Designer.cs:97-104`）孤立在表单上方，无标签、无占位提示 | P2 | 低 |
| U8 | DPI 与缩放整理：`app.manifest` 声明 `PerMonitorV2` 但 `Program.cs` 未 `Application.SetHighDpiMode`；`tableLayoutPanelSettings` 行高固定 `36F`，列宽 `100/90`（`Designer.cs:119-158`）；`MinimumSize`(600×697) 大于默认 `ClientSize` 高度 658（`:529/537`） | 125%/150% 缩放下固定行高易裁切复选框文字；默认尺寸被 `MinimumSize` 反向撑大，首次打开布局与设计态不一致 | P1 | 中。改行高为 `AutoSize` + 统一 `AutoScaleMode`，需在多档 DPI 下逐项目视（本环境做不到） |
| U9 | Banner 处理：`SizeMode=Zoom` 的 628×91 位图会按比例留白/失真，且小窗口下吃掉 91px 垂直空间 | 视觉与空间占用双重问题。可改为 `StretchImage` + 固定宽高比容器，或允许折叠 | P2 | 低（需替换/重裁资源，`MainForm.resx` 为 base64，改动要走 Designer） |
| U10 | 连接状态反馈：底部 `StatusStrip` 显示"最近连接/成功/失败/耗时"，并在连接中禁用重复点击 | `todo.md` 未完成的"连接状态指示器"；目前点 Connect 后除 mstsc 弹窗外无任何反馈，用户会重复点击拉起多个会话 | P2 | 中。需要会话跟踪（见 F5），否则只能显示静态文本 |
| U11 | 树视觉：分组/主机图标改为正式尺寸图标（含 16/20/24px 多尺寸），并记忆展开/折叠状态、按名称排序 | 图标是运行时用 `Graphics` 手绘的 16px 色块（`:953-981`），高 DPI 下发虚；节点按 `Id` 顺序而非字母序；`PopulateTree` 每次 `ExpandAll()`（`:1032`）丢掉用户折叠状态 | P2 | 低。手绘改资源文件即可；排序要定义规则（是否分组内置顶） |
| U12 | 统一界面语言：当前 UI 英文、错误对话框中文（`ShowError`/导入提示）、`Prompt` 按钮又是英文 Ok/Cancel（`:1407-1408`），注释中英混排 | 同一窗口内语言来回切换，观感与专业度都受损；后续做帮助/文档也难统一 | P2 | 低。建议统一中文，或抽 `.resx` 做资源化（成本更高） |
| U13 | 对话框体系统一：`ShowError`/`ShowValidationDialog`/`Prompt` 都是手写 `Form` + 绝对坐标（`:1279-1419`），固定 400×150，长文本/高 DPI 下会被裁；图标、字体与系统对话框不一致 | 视觉碎片化最明显的地方；也难复用 | P2 | 中。可改用 .NET 8 自带 `TaskDialog`/`TaskDialogPage`（需 `Application.SetCompatibleTextRenderingDefault` 检查）或抽一个 `DialogBase` |
| U14 | 编辑态视觉标识：右侧表单进入编辑时给面板加边框/标题"编辑中"，树中该节点名后加 `*` | 现在只能靠 Save/Cancel 是否可见来判断，容易误操作 | P2 | 低（依赖 D9 的 dirty 状态） |
| U15 | 快捷键可发现性：菜单/关于页列出 Ctrl+N / Ctrl+S / Ctrl+D / F5 / Delete | 快捷键只在 `ProcessCmdKey`（`:38-79`）里，无任何 UI 提示；`Ctrl+D` 分支里还有一个未使用的 `ToolStripMenuItem`（`:73`） | P3 | 低 |
| U16 | 关于页重做：加图标/版本/仓库链接排版，修掉固定 325×145 与 `AssemblyInfo` 版本号 1.0.4 | 目前是三行 `Label` + 一个链接，和主界面风格脱节 | P3 | 低 |
| U17 | 深色模式 / 主题化 | .NET 8 WinForms 无内建 `SetColorMode`（.NET 9 才有），需自绘所有控件或引第三方库 | P3（暂缓） | 高。收益不确定、回归面极大，不建议本轮做 |
| U18 | 托盘常驻 + 单实例（重复启动激活已有窗口） | 不关闭窗口时反复启动会产生多个实例同时写同一个 SQLCipher 库 | P3 | 中。与 F10 并发问题相关，需一起考虑 |

---

## 4. 功能完善清单

| 编号 | 改动点 | 理由 | 优先级 | 风险 |
| --- | --- | --- | --- | --- |
| F1 | 连接前可达性检测改为异步 + 可关闭 + `TCP 3389` 探测 | `PingHost`（`:598`）在 UI 线程同步 `Send(host, 2000)`，最长卡 2 秒；ICMP 被防火墙拦截是常态，导致每次连接都弹"主机不可达，是否仍然连接"，形成"狼来了"。建议 `await` + 超时 1.5s + TCP 探测 + 设置项"连接前检测" | P1 | 低。异步化要保证 Ping 对象正确释放；取消/超时不能让按钮永久禁用 |
| F2 | 连接会话跟踪：记录每次启动的 mstsc 进程，退出时按 `KeepOpening` 决定是否关闭主窗口 | 现在任一 mstsc 退出都会在 `KeepOpening=false` 时关闭主窗口（`:576-588`），多会话时最后一个没退出也照样关；异常路径全被空 catch 吞掉 | P2 | 中。要处理进程已退出/权限不足取不到退出码；`BeginInvoke` 到已释放窗体会抛异常 |
| F3 | 连接历史落地：写 `ConnectionHistory` 表（表已建，`DatabaseContext.cs:114-120`，无仓储、无写入、无 UI） | 已有表结构却完全未使用；历史是"最近连接/收藏/状态栏"的数据源，成本极低收益高 | P2 | 低。注意删除 Profile 时的孤儿记录（无外键），以及历史表增长上限 |
| F4 | 最近连接 / 收藏置顶 | 高频场景是"连昨天那台"，现在每次都要在树里找 | P2 | 低（依赖 F3）。需要定义"最近"排序与置顶交互 |
| F5 | 一键备份/恢复（DB + `rdp-files` + 日志打包 zip / 解包恢复） | `todo.md` 未完成项；便携应用的核心卖点是"整个文件夹即备份"，但用户并不知道要备份哪些文件，也没有安全恢复入口 | P1 | 中。恢复时要处理"库被占用"（需先关闭连接/提示重启）、覆盖确认、跨机 `Filename` 失效 |
| F6 | 日志查看/导出界面（`Logger.GetLogPath()`/`Clear()` 已就绪但无入口） | `todo.md` 未完成项；出问题时用户只能自己去 exe 目录翻文件，且不知道日志在哪 | P2 | 低。日志含主机名/用户名，导出前提示脱敏 |
| F7 | 导入导出补全：CSV 支持导入（现仅 JSON，`MainForm.cs:1117-1124`）；CSV 写 UTF-8 BOM（现无 BOM，Excel 中文乱码）；`EscapeCsv` 处理换行/前后空格（`:1111-1115`）；JSON 增加 `schemaVersion`；导入时重置 `Filename` | 导出 CSV 却导不回来；换行符会破坏 CSV 结构；导入他人 JSON 时 `Filename` 被原样保留，可能指向不存在路径甚至写到 `rdpDir` 之外 | P2 | 中。`Filename` 重置会改变用户已有相对路径预期，需要"存在则用、不存在则重建"的兼容策略 |
| F8 | 高级参数面板（受控键值编辑 + 生效值预览），不要整段 Raw .rdp 覆盖 | 文档里的 `RawRdp` 方案未落地；而现有 `PrepareRdpFile` 已"保留未知键 + 覆盖已知键"（`Profile.cs:114-202`），加上 Options 按钮打开 `mstsc /edit`，多数高级场景其实已有出口。整段原文覆盖会与自动生成字段（full address/password/分辨率）冲突，风险高于收益 | P2 | 中。键值编辑要白名单化，避免用户改坏 `password 51:b:`；预览要能对比"当前文件 vs 将写入" |
| F9 | RD Gateway 支持：模型 `Gateway{Hostname, Port, CredentialSource, UsageMethod, ProfileUsage, ValidateCertificate}` + 高级面板 + `.rdp` 写入 | 企业环境刚需，且是纯"增量键"，不改现有生成逻辑，回归面可控。`todo`/issue 模板已列 | P2 | 中。必须真网关环境验收；网关凭据与普通密码的存储方式要分开决策（可能引入 Credential Manager） |
| F10 | 凭据存储演进：DPAPI（已有）→ 可选 Windows Credential Manager / 主密码，并支持旧数据迁移 | 现状是"`.rdp` 里 DPAPI + 库里 DES 硬编码"，安全语义不一致；导出 JSON 带可逆密文，跨机可解 | P2（需产品决策） | 高。涉及加密格式、跨机可移植性、忘记主密码的后果。建议"新写新版、旧版可读"，不强制迁移 |
| F11 | 重连策略：进程退出后按次数/间隔/退避重启 | `todo` 有，但 mstsc 无会话内重连 API，只能做到"进程级重试"；自动重试还可能触发域账号锁定 | P3（暂缓） | 高。建议先只做"失败提示 + 手动重试"，不做自动重连 |
| F12 | 模型字段与 UI 对齐：`AuthenticationLevel`、`EnableCredSSPSupport` 已在模型/DB/`.rdp` 生成里（`Profile.cs:79-80`），但**无任何 UI**，用户无法修改 | 属"半成品配置"：字段存在、会被写进文件，但不可见不可调，容易让人误以为默认值就是全部 | P2 | 低。可放进 F8 的高级面板；若判定无用则一并删除，避免继续扩散 |
| F13 | 数据一致性：分组重命名/删除的边界 | 重命名用 `p.GroupName == oldName`（大小写敏感，`:258`），而新增分组判重是 `OrdinalIgnoreCase`（`:186`）；`SaveGroups` 的重命名实现是"插新名 + 删旧 Id"（`Config.cs:159-189`），组 Id 会漂移；删除分组会连同组内 Profile 一起删但对话框不列清单 | P2 | 中。统一比较规则；重命名改为 `UpdateGroup`（仓储已有方法却未使用）；删除前展示将删除的条目数 |
| F14 | 分辨率/屏幕模式的"非预设值"保护 | `LoadAdvancedSettings` 找不到匹配分辨率时回落到索引 2（1280×720，`:672-676`），随后保存会把导入的 2560×1080 等自定义值**静默改写成 1280×720**——数据丢失 | P1 | 低。改为"不在列表则插入自定义项并选中"，或改用可输入 `ComboBox` |
| F15 | 单实例 + 数据库并发保护（`busy_timeout` / WAL / 写锁） | 无单实例控制，双开时两个进程写同一 SQLCipher 文件，可能出现 `database is locked` 或互相覆盖设置 | P2 | 中。SQLCipher 下 WAL 需确认版本支持；单实例可用命名 Mutex |
| F16 | `.rdp` 文件写入编码显式化 | `StreamWriter` 未指定编码（`Profile.cs:209`），含中文用户名/主机名时 mstsc 解析可能异常 | P2 | 低，但需 Windows 实测（UTF-16LE 带 BOM 是 mstsc 的常见格式） |
| F17 | 自动化测试与 CI 基线 | 仓库零测试、无 CI，任何改造都只能靠手点。可先把纯逻辑抽出来测：`StringUtil` 加解密、CSV 转义、`ValidateProfiles`、`.rdp` 键合并（需把 `PrepareRdpFile` 的文件 IO 拆成"文本生成 + 落盘"） | P1 | 中。CI 必须 `windows-latest`（WinForms/Costura/SQLCipher）；但纯逻辑测试可以跨平台跑，先建这条线成本最低 |

---

## 5. `todo.md` 待办逐项判断

| 待办 | 现状 | 建议 | 理由 |
| --- | --- | --- | --- |
| Raw .rdp（原始文本编辑） | 代码未实现；文档误标"已实现"；`RdpFile.cs` 空类 | **改造后再做**：不做整段覆盖，改"高级键值面板 + 预览/差异"（F8） | 现有"未知键保留 + Options(mstsc /edit)"已覆盖大半需求；整段覆盖会与自动生成字段打架 |
| RD Gateway | 完全未实现 | **值得先做**（F9，P2 首位） | 纯增量键、不改现有路径、企业刚需；风险主要是验收环境 |
| 重连策略 | 未实现 | **最后做或降级**为"失败提示 + 手动重试"（F11） | mstsc 无会话内重连；自动重试有账号锁定风险，收益与风险不匹配 |
| 凭据存储 | `.rdp` 用 DPAPI；库内 DES 硬编码 | **先止血再演进**：先替换 DES/硬编码口令（D6），再谈 Credential Manager（F10） | 迁移成本随时间上升；但完整方案需要产品决策，不能架构单方面拍板 |
| 完整备份/恢复 | 未实现 | **优先做**（F5，P1） | 成本低、直接兑现"便携可备份"卖点，且能兜住用户误操作 |
| 操作日志查看界面 | 未实现（Logger 已就绪） | **优先做**（F6，P2 中偏前） | 只差一个对话框，投入产出比最高 |
| 连接状态指示器 | 未实现 | **拆两步**：先状态栏静态反馈（U10），再依赖历史/会话跟踪做动态状态（F2/F3） | 一次性做完整状态机成本被低估 |

**排序结论**：先修 D2/D3/D5 这类"地基 + 一眼可见的坏行为"，再做 F5/F6（低成本高感知），然后 F9 Gateway，最后 F8/F11/F10。

---

## 6. 建议分阶段路线

| 阶段 | 目标 | 包含项 | 出口标准 |
| --- | --- | --- | --- |
| S0 质量基线 | 让改造有安全网 | D1-D5、D7、D10、F17（先加纯逻辑测试 + Windows CI 冒烟） | Windows 构建通过；手动用例全绿；测试可在 CI 跑 |
| S1 主流程可用性 | 新用户能自解释地完成"建条目→连接→改→删" | D8、D9、U1-U4、U7、U8、F1、F14 | 空库首启可见可编辑；未保存离开有提示；125%/150% DPI 不裁切 |
| S2 数据与运维 | 兑现便携卖点 | F5、F6、F3、F4、F7、U10 | 可一键备份/恢复；日志可在界面查看导出；CSV 能往返 |
| S3 高级连接 | 企业场景 | F8、F9、F12、F13、F16 | 网关连接在真实环境验收；高级键值改动可预览可回滚 |
| S4 安全与稳定性（需产品决策后启动） | 凭据与并发 | D6、F10、F15、U18、F2 | 新格式落地且旧数据可读；双开无写冲突 |

拆分建议：每个阶段内按"1 个 PR = 1 个可独立回滚的改动"提交，S0 的测试基建先行，避免后续 UI 改造无回归手段。

---

## 7. Windows 构建机验证清单（动手前）

1. `dotnet build` 是否通过（重点看 `SignAssembly=true` 但无 key 文件、`packages.config` 与 `PackageReference` 并存是否报错）。
2. 全新目录启动：是否出现空树 + 右侧锁死（验证 D3）。
3. 连续执行"保存 → 重启 → 保存"两次以上：是否出现 `file is not a database` / 已释放对象（验证 D5）。
4. 编辑态按 Ctrl+S：是否真的保存（验证 D2）。
5. 删除条目后直接点 Connect：是否仍能连上已删条目（验证 D7）。
6. 从"开始菜单快捷方式"和"双击 exe"两种方式启动，检查 `rdp-files` 落在哪个目录（验证 D4）。
7. 125% / 150% DPI 下：右侧复选框、底部按钮、自绘对话框是否被裁切（U8/U13）。
8. 真实网关环境：Gateway 参数写入后能否连通（F9 验收前提）。
