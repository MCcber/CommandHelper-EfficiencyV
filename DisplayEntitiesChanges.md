# 展示实体编辑功能改动说明

> 日期：2026-12-25
> 范围：展示实体生成器的场景文档、预设、真实三维预览、文件系统与视口变换手柄；第二轮补充底部停靠页签、方块面贴图与光照、检查器字段和视口工具按钮
> 说明：`CBHK/README.md` 现存内容是数据包版本迁移设计，与本次改动无关，未覆盖；本文档为新建的同类改动汇总。

---

## 1. 场景文档与编辑会话

- `.mcscene` 文档升级到 v2，持久化 `transform`（平移 `translation`、左旋转 `left_rotation`、缩放 `scale`、右旋转 `right_rotation`）、`pivot`、`display`、`model_source`、`keyframes` 与场景设置。
- 读写逻辑保留原始 JSON 中未识别的嵌套键；字段校验失败时返回中文原因，而不是静默丢弃。
- 新增快照事务式撤销/重做：支持事务开始、提交与取消；撤销后若原选中节点已不存在，自动回填到最近的祖先节点。
- 编辑页支持页签脏标记、保存（含 `Ctrl+S`）、撤销/重做（`Ctrl+Z` / `Ctrl+Y`），关闭页签或窗口时执行三态确认。
- 预设成员插入在选中节点之下执行；没有选中节点时插入到根级；每次插入是一步独立撤销。

## 2. 求值与命令输出

- 新增纯函数场景求值器：支持 `linear`、`step`、`slerp` 关键帧插值，按父子层级合成世界矩阵，并在关键帧头尾范围外保持端点值。
- 输出配置覆盖 1.19.4 到最新版本：区分 `function` / `functions` 注册表名、各版本 `pack_format`，以及物品与文本命令的版本分层。
- 新增 SNBT 写出器、命令写出器（当前时刻与完整动画）和数据包生成/导出清理逻辑。
- 新增探针用例：`display-scene-document`、`display-scene-session`、`display-scene-evaluator`、`display-snbt-format`、`display-command-golden`、`display-datapack`。

## 3. 原版预设成员与选择弹窗

- 预设不再硬编码 4+4 个成员，而是按场景 `target_version`（默认 `26.3`）从注册表加载全部原版方块与物品并去重、排序；当前资产下约为 1286 个方块、1658 个物品。
- 点击预设成员后只实例化单个成员，生成对应的 `minecraft:block_display`（携带 `block_state`）或 `minecraft:item_display`（携带 `item`）节点。
- 预设入口放在文件系统树右键「新建」二级菜单中，不再占用视口顶部悬浮区。
- 新增模态预设选择弹窗：搜索过滤、虚拟化列表、成员图标；选中成员后插入并自动选中新节点。右键在场景文件上打开预设时先切到该场景。
- 图标继续使用 XAML `Geometry` 路径（`F0 M ... Z`）矢量图并沿用 `DisplayEntityBlockIcon` / `DisplayEntityItemIcon`；不新增位图或字符图标。

## 4. 真实三维预览

- 新增 `IPreviewScene` 抽象，`PreviewViewport` 改为面向该接口，继续复用原有相机、灯光、视角立方体和机位逻辑。
- 新增 `DisplayEntitiesPreviewScene`、`DisplayEntitiesPreviewViewModel` 与 `DisplayEntitiesPreviewModelFactory`：
  - 方块按面贴图图集与逐面 UV 的 geo、物品通过 `item_sprite.geo.json`，经 `GeoModelParser` + `GeoMeshBuilder` 转换为真实三维模型（方块面贴图见第 9 节）。
  - 方块面贴图取自 `Resource/Common/Image/Block`；物品与文本使用 `Resource/ImageSet` 实际纹理，缺失时使用确定性 tile 回退（见第 9 节）。
  - 预览场景按节点层级合成世界矩阵；隐藏节点保留层级但不计入可见包围盒。
- 编辑页移除顶部 2D/3D 切换按钮与旧的自定义切换样式，统一使用既有的 `VectorToggleTextButtonStyle`；保留原有左侧场景树/文件系统、中间页签/视口、底部停靠面板、右侧属性面板与状态栏布局。
- 编辑页 XAML 视口替换为真实 `PreviewViewport` 承载的展示实体预览，并保留占位提示。
- 新增探针用例：`display-preview-scene`、`display-preset-groups`。

## 5. 文件系统树

- 文件系统面板固定一个名为 `root` 的根节点，绑定当前解决方案目录；该节点不可删除、不可重命名。
- 文件树扫描真实目录（空文件夹也显示）；右键「新建文件夹...」会创建真实目录，场景/文件夹的创建、删除、重命名与已打开页签保持同步。
- 展示实体场景文件统一使用 `.mcscene` 后缀：
  - 右击「新建」默认命名为 `name.mcscene`；重名时依次为 `name 2.mcscene`、`name 3.mcscene`，依此类推。
  - 重命名若输入 `custom`，自动补成 `custom.mcscene`。
  - 空状态下的新建场景按钮复用同一命名入口。
- 新增探针用例：`display-file-tree`，包含上述命名断言。

## 6. 视口变换手柄（本次接通）

之前只完成了模型预览与场景树选择，实例化出来的节点没有可直接操作的变换手柄，也没有把拖拽结果写回结构化变换。本次已将第一轮计划的变换编辑完整接到实例化模型上：

### 6.1 选中同步

- 左键点击视口内的模型，通过命中测试找回对应节点 id，再按「合并」规则选中场景树中的对应节点。
- 场景树切换选中节点时，视口同步显示该节点当前模式的手柄；点击空白处清空选中。
- 隐藏节点不参与视口模型选中。

### 6.2 模式与工具栏

- 新增 `DisplayEntitiesGizmoMode`：`Select`、`Move`、`Pivot`、`Rotate`、`Scale`、`Shear`。
- 视口悬浮模式工具栏初始为左上角 `VectorToggleTextButton`；第二轮改为视口右侧 `VectorFlatImageButton` 两列竖排（见第 9 节），包含：
  - 选择、平移、轴心、旋转、缩放、切变、吸附。
- 单选模式重复点击仍保持选中；吸附开关可切换。
- 吸附步长：平移 `1/16`、旋转 `15°`、缩放 `0.25`、切变 `0.05`。

### 6.3 各模式手柄与计算

- **平移（Move）**：
  - 三根红/绿/蓝轴箭头：按屏幕拖动量沿轴向换算世界位移，再经父节点世界线性逆矩阵换算回父空间 `translation`。
  - 中心圆点：在面向相机的平面上自由拖动。
- **轴心（Pivot）**：
  - 黄色十字标记；在相机平面拖动，世界位移经节点世界线性逆矩阵换算回局部坐标，实时更新节点 `pivot` 并随文档保存。
- **旋转（Rotate）**：
  - 三色旋转环按节点朝向投影到屏幕；拖动时用射线与环平面的交点累计相邻帧角度，避免跨越 ±180° 跳变。
  - 以局部轴心为支点构造局部旋转矩阵，再经 `DisplayEntitiesTransform.FromMatrix` 折回结构化字段。
- **缩放（Scale）**：
  - 三轴末端方块与中心方块；轴手柄按屏幕拖动比例缩放对应轴，中心手柄等比缩放。
  - 修改 `scale` 后以「轴心在父空间位置保持不变」补偿 `translation`。
- **切变（Shear）**：
  - 六个有序轴对（X←Y、X←Z、Y←X、Y←Z、Z←X、Z←Y）小方块标记；沿被切变轴投影方向拖动。
  - 构造局部剪切矩阵并围绕轴心应用，再经 `FromMatrix` 折回结构化变换；这是本轮唯一按帧执行分解的模式。
- **选择（Select）**：不绘制手柄，仅用于点选模型。

### 6.4 实时预览与撤销

- `DisplayEntitiesPreviewScene` 新增节点条目表，记录所有节点的快照、父子关系、局部/世界矩阵与模型组。
- 拖拽过程中调用 `UpdateNodeTransform`，只重算被拖节点及其后代的世界矩阵、模型组变换和包围盒，不重建 geo 几何。
- 拖拽事件与撤销事务对接：
  - `DragStarted` → `DisplayEntitiesSceneEditor.BeginGizmoEdit(mode)` 开启事务；
  - `TransformChanged` / `PivotChanged` → 写入当前节点 `Transform` / `Pivot`，事务内不单独记步；
  - `DragCompleted` → `CommitGizmoEdit()` 提交为一步撤销；
  - `DragCancelled`（按 `Esc` 或丢失鼠标捕获）→ `CancelGizmoEdit()` 回填起点快照并刷新预览。
- 提交或取消后由 `DisplayEntitiesPreviewViewModel` 订阅会话变化重建预览场景，树节点与手柄保持一致。

### 6.5 涉及文件

新增：

- `CBHK/Model/Preview/DisplayEntitiesGizmoMode.cs`
- `CBHK/CustomControl/ThreeD/DisplayEntitiesPreviewViewport.cs`

修改：

- `CBHK/CustomControl/ThreeD/PreviewViewport.xaml` / `.xaml.cs`：新增叠加 `GizmoCanvas` 与派生视口访问入口。
- `CBHK/Model/Preview/DisplayEntitiesPreviewScene.cs`：节点条目表、`UpdateNodeTransform`、世界/父世界矩阵查询、隐藏节点命中等。
- `CBHK/ViewModel/Component/DisplayEntitiesAnimation/DisplayEntitiesPreviewViewModel.cs`：模式、吸附状态与模式切换命令。
- `CBHK/ViewModel/Component/DisplayEntitiesAnimation/DisplayEntitiesSceneEditor.cs`：按 id 选中及手柄编辑事务入口。
- `CBHK/View/Component/DisplayEntitiesAnimation/DisplayEntitiesAnimationEditorView.xaml` / `.xaml.cs`：替换视口控件、添加模式工具栏、连接视口选中与手柄事件。
- `CBHK.Probe/Gates.DisplayEntities.Preview.cs`：补充节点变换实时更新、模式切换/吸附、轴心旋转数学断言。

## 7. 验证结果

- 构建：`"D:\VisualStudioProject2026\MSBuild\Current\Bin\MSBuild.exe" CBHK.sln /nologo /v:m` 通过，0 错误（仅有既有警告）。
- 快速回归：`pwsh -File CBHK.Probe/regress.ps1 -Mode Quick -SkipBuild` 结果为 `Total 16, succeeded 16, failed 0, missing 0`，退出码 0（较第一轮 15 项新增 `display-block-textures`）。
- 预览探针断言（第一轮新增）：
  - 拖拽中更新节点变换会刷新世界矩阵、子层级与包围盒；
  - 视口手柄模式可切换且重复点击保持选中；
  - 吸附开关可切换；
  - 局部轴心旋转经 `FromMatrix` 折回后轴心不动、几何绕轴心旋转 90°。
- 第二轮探针断言（`display-block-textures`）：`acacia_log` 解析为侧/顶面贴图、图集为 64×16、geo 逐面 UV 正确、六面网格为 24 顶点 / 36 索引 / 24 UV；8 个样本方块可解析；26.3 注册表覆盖率 ≥95%（实测 1260/1286，贴图索引 1270 张）；未命中的 `cactus` 返回空并走平均色回退。
- 真机界面核对（对已构建的 CBHK 窗口用 UI Automation 触发按钮/输入框/页签并截图比对）：
  - 添加 `BlockDisplayer` 节点后检查器出现 13 个变换字段、11 个展示属性字段、4 个 billboard 切换与 `block_state` 输入框（共 25 个输入框）；
  - 将 `block_state` 设为 `minecraft:acacia_log`、`minecraft:diamond_block` 后预览六面贴图与明暗光照正确；
  - 平移/切变模式按钮切换后 gizmo 手柄随之变化，激活按钮出现深色内框；
  - 底部「动画 / 输出」页签可切换且选中标记竖条正常；
  - 默认窗口尺寸 2100×1290 下视口右侧两列按钮与右下 ViewCube 不再重叠；
  - 关闭有未保存修改的场景页签/窗口时弹出「关闭场景」三态确认对话框。
- 未运行 `-Mode Full`；工程无测试框架，以上为构建、探针回归与真机界面核对，不代表测试框架通过。

## 8. 已知未完成与待确认项

- 时间轴、播放预览（计划阶段 D2–D4）尚未实现。
- 输出停靠面板（计划阶段 E4–E5）尚未接线。
- 菜单快捷键最终整理（阶段 F）未完成；当前仅有 `Ctrl+S`、`Ctrl+Z`、`Ctrl+Y` 与拖拽时的 `Esc` 取消。
- 真机核对目前只覆盖 UI Automation 触发的按钮、输入框与页签操作及截图比对；鼠标拖拽手感与旋转方向仍未经人工逐项点验。
- 主题切换未在真机上演练；第二轮新增控件均使用主题资源与本地动态资源样式。
- 方块面贴图覆盖 1260/1286 个 26.3 方块，未命中的 26 个（空气、头颅、仙人掌、磨石、海带、脚手架、甘蔗等）回退为图标不透明像素平均色的纯色面；物品与文本仍使用 `Resource/ImageSet` 图标，缺失时为确定性 tile 回退。
- 26.x 的 `pack_format` / NBT 细节仍需按 mcdoc 或实际游戏测量进一步核对。
- 预览场景每次提交后重建会按场景挂载流程复位机位；若需要在连续拖拽之间保持镜头不动，可后续单独处理。

## 9. 第二轮：编辑页界面与预览完善

### 9.1 底部停靠栏改为本地页签

- 底部「动画 / 输出」停靠栏由文字切换按钮改为 `VectorIconTextTabControl` + 两个 `VectorIconTextTabItem`（`VectorTabControlStyle` / `VectorIconTextTabItemStyle`，头文本「动画」「输出」，宽 88、高 36，使选中标记竖条完整显示）。
- 动画页继续承载 `TimelineToolContainer`；输出页的命令/数据包切换与占位文案保持不变。
- `DisplayEntitiesAnimationEditorViewModel` 删除不再使用的 `IsAnimationDockSelected`、`IsOutputDockSelected`、`ShowAnimationDockCommand`、`ShowOutputDockCommand` 与 `SelectDock`。

### 9.2 方块六面贴图、平滑光照与抗锯齿

- 新增 `CBHK/Utility/Data/DisplayEntities/DisplayEntitiesBlockTextures.cs`：
  - 扫描 `Resource/Common/Image/Block` 下的 16×16 面贴图建索引，按方块 id 解析为侧 / 顶 / 底 / 正面四张贴图（规则表覆盖旧版扁平化前命名、木类、染色、铜氧化与派生形状等）。
  - 四张贴图拼成 64×16 图集，生成逐面 `uv` / `uv_size` 的 geo JSON（`north` 用正面、`south`/`east`/`west` 用侧、`up` 用顶、`down` 用底），经 `GeoModelParser` + `GeoMeshBuilder` 构建，走盔甲架同款网格与受光 `CreateLitMaterial` 材质。
  - 26.3 注册表命中 1260/1286 个方块（贴图索引 1270 张）；未命中返回空并走回退。
- `DisplayEntitiesPreviewModelFactory`：方块分支改为按方块 id 缓存上述图集模型；未命中时回退为图标不透明像素平均色的 16×16 纯色面（`GetBlockFallbackMaterial` / `CreateAverageColorTile`），保留 `CreateFallbackTile` 兜底。物品与文本分支不变。
- `CBHK/CBHK.csproj`：`Resource/Common/Image/Block` 的逐条 `Content` 复制改为 `**/*.png` 通配复制（`PreserveNewest`）；该目录为 release-only 资产，缺失时运行期回退。
- `DisplayEntitiesPreviewViewport` 构造中显式设置 `ViewHost.MSAA = Four`、`ViewHost.FXAALevel = None`；光照沿用基类 `PreviewViewport.ApplyLighting` → `ModelLighting.ApplyForModel`（六向平滑底光，`NaturalLightEnabled=True`）。
- 新增探针用例 `display-block-textures`（`CBHK.Probe/Gates.DisplayEntities.BlockTextures.cs`），并在 `CBHK.Probe/Program.cs` 与 `CBHK.Probe/regress.ps1` 注册。

### 9.3 顶部动画 / 脚本按钮底边

- 顶部工作区切换的两个 `VectorToggleTextButton` 增加 `OriginBottomHeight="3"`（控件默认 6）。

### 9.4 检查器按 mcdoc 字段生成滑块与数字框

- 删除「选中节点」卡片、「变换（占位）」卡片、「关键帧（占位）」卡片与界面骨架提示，状态栏右侧占位文案一并移除。
- `DisplayEntitiesDisplayData` 补 `start_interpolation`、`interpolation_duration`、`teleport_duration` 三个 `int?` 字段，并同步克隆、相等比较、哈希、读取与写出。
- 新增 `DisplayEntitiesInspectorField` 与 `DisplayEntitiesInspectorViewModel`；`DisplayEntitiesSceneEditor` 增加 `ActiveSession`；`DisplayEntitiesAnimationEditorViewModel` 增加 `Inspector`。
- 字段依据 `CBHK/Resource/vanilla-mcdoc/java/world/entity/display.mcdoc` 的 `DisplayBase` 与 `BlockDisplay`：
  - 变换（13 行）：平移 X/Y/Z、左旋转欧拉角 X/Y/Z、缩放 X/Y/Z、右旋转四元数 X/Y/Z/W；
  - 展示属性（11 行）：阴影半径、阴影强度、起始插值、插值时长、传送时长、可见范围、宽度、高度、天空亮度、方块亮度、发光颜色；
  - `billboard`：`fixed` / `vertical` / `horizontal` / `center` 四个 `VectorToggleTextButton`；
  - 方块状态：`block_state` 输入框（`VectorTextBox`）与只读属性摘要，仅方块展示实体显示。
- 每行使用 `Input:VectorSlider` + `Input:VectorNumbericUpDown`（`InspectorSliderRowTemplate`）。拖动滑块期间开启一次事务、拖动结束提交（一步撤销）；数字框每次提交一步离散编辑（`RecordDiscreteEdit`）；取值按 mcdoc 约束钳制（亮度 0–15、传送时长 0–59、发光颜色 0–16777215、阴影强度 0–1 等），右旋转分量写回前归一化，零四元数拒绝。
- 不可编辑节点（未选中、`Root`、`Marker`）显示提示文案并隐藏字段区。

### 9.5 视口工具按钮改为盔甲架右侧样式与矢量图标

- 移除视口左上角 `#CC1F1F1F` 叠加层与 7 个文字按钮，改为视口右侧悬浮 `VectorFlatImageButton`（36×36，`VectorFlatImageButtonStyle`，与盔甲架视口右侧一致），保留原命令绑定与 ToolTip。
- 激活态以 `CommonForeground` 2 DIP 内框叠加显示（`IsHitTestVisible=False`，绑定 `Preview.IsSelectMode` 等状态）。
- 新增 7 个纯矢量 `DrawingImage` 图标（24×24、白色几何）：选择、平移、轴心、旋转、缩放、切变、吸附。
- 7 个按钮分两列竖排（左列 选择/平移/轴心/旋转，右列 缩放/切变/吸附），避免默认窗口尺寸下压到右下 ViewCube。

### 9.6 涉及文件

新增：

- `CBHK/Utility/Data/DisplayEntities/DisplayEntitiesBlockTextures.cs`
- `CBHK/ViewModel/Component/DisplayEntitiesAnimation/DisplayEntitiesInspectorField.cs`
- `CBHK/ViewModel/Component/DisplayEntitiesAnimation/DisplayEntitiesInspectorViewModel.cs`
- `CBHK.Probe/Gates.DisplayEntities.BlockTextures.cs`

修改：

- `CBHK/View/Component/DisplayEntitiesAnimation/DisplayEntitiesAnimationEditorView.xaml` / `.xaml.cs`
- `CBHK/ViewModel/Component/DisplayEntitiesAnimation/DisplayEntitiesAnimationEditorViewModel.cs`
- `CBHK/ViewModel/Component/DisplayEntitiesAnimation/DisplayEntitiesSceneEditor.cs`
- `CBHK/Model/DisplayEntitiesAnimation/DisplayEntitiesDisplayData.cs`
- `CBHK/Utility/Data/DisplayEntities/DisplayEntitiesPreviewModelFactory.cs`
- `CBHK/CustomControl/ThreeD/DisplayEntitiesPreviewViewport.cs`
- `CBHK/CBHK.csproj`
- `CBHK.Probe/Program.cs`、`CBHK.Probe/regress.ps1`

## 10. 第三轮：场景/文件上下文菜单与视口工具栏（2026-12-25）

- 场景面板移除空状态的「新建2D场景 / 新建3D场景」按钮，改为场景面板空白右键菜单（添加子节点、实例化子场景、粘贴）与节点右键菜单（截图成员 + 粘贴）；菜单图标采用本地 SVG 矢量资源并通过可勾选项显示「作为唯一名称访问」。
- 节点业务：节点剪贴板（剪切/复制/粘贴/创建副本，跨页签、重新生成 Id）、添加子节点/更改类型/重命名/上移下移/重设父节点/新父节点/设为场景根节点、实例化子场景并记录依赖、附加 `.mcfunction` 脚本、将分支保存为场景、复制节点路径、唯一名称校验、本地只读节点文档；全部写入节点或场景设置的操作进入现有会话事务。
- 文件系统面板：固定 root 根目录并识别 `.mcscene`、`.mcfunction`、`.json`、图像与 `.txt` 文件；顶部新增后退/前进历史、搜索与排序；右键菜单按空上下文、场景、文件夹与普通文件分别提供新建、打开/运行、继承、主场景、实例化、依赖、所有者、复制/移动/删除、收藏、终端/外部程序/资源管理器等真实业务，移除占位项。
- 模型：`.mcscene` 新增 `uid`、`parent_scene`、`dependencies` 与节点 `unique_access`、`scripts`；`.mcsln` 新增 `main_scene`；`home.json` 新增场景收藏（保留解决方案收藏）；新增节点子树复制与场景引用关系查询帮助器，相关探针（`display-file-tree`、`display-scene-document`）已扩展。
- 视口工具栏改为视口顶部左上角横向排列的 28 DIP `VectorToggleImageButton`，新增 Toggle 样式在选中时于底边绘制跟随主题色的长方形；7 个按钮 ToolTip 接入中英本地化资源。

## 11. 第四轮：职责拆分、命令对象与处理器重构（2026-12-25）

- 节点菜单动作拆为 `Commands/` 下独立命令类（`IDisplayEntitiesNodeCommand` + `DisplayEntitiesNodeCommandDispatcher` + `DisplayEntitiesNodeStructure`/`DisplayEntitiesNodeClipboard`/窄对话框适配器）；`DisplayEntitiesSceneEditor` 只保留选择合并、事务、视口拖拽与调度转发，原 XAML 命令名与快捷键不变。
- 文件种类按处理器多态化（`DisplayEntitiesFileKindHandler` 各子类 + `DisplayEntitiesFileKindRegistry`）；`DisplayEntitiesFileContextMenuBuilder` 按能力生成菜单描述，打开右键菜单前由 `DisplayEntitiesFileMenuPresenter` 填充 `VectorTextMenuItem`，移除 `FileTree.Show*` 显隐标志和静态大菜单绑定。
- 抽出 `DisplayEntitiesSceneDocumentRepository`、`DisplayEntitiesSceneDependencyGraph`（静态关系类保留兼容转发）、`DisplayEntitiesSceneMetadataService`、`DisplayEntitiesSceneInstantiationService` 与 `DisplayEntitiesFileSystemMutationService`；Explorer 只保留解决方案/树刷新/对话框协调，重复的实例化与继承/分支创建路径合并。
- 协作者通过 `IDisplayEntitiesSceneTargetHost`、`IDisplayEntitiesFileHost`、`IDisplayEntitiesSceneTabHost`、`IDisplayEntitiesStatusReporter` 窄接口交互。
- 文件树拆出 `DisplayEntitiesSelectionHistory`、`DisplayEntitiesFileTreeQuery`、`DisplayEntitiesFileTreeBuilder` 与 `DisplayEntitiesFileTreeNodeNavigation`，`DisplayEntitiesFileTree` 缩为视图状态协调者。
- 探针扩展：`display-file-tree` 新增 SelectionHistory、处理器/能力/菜单 Builder、节点命令事务撤销、实例化 Plan/防环、文件变更服务断言；ADR/GLOSSARY 同步记录。
