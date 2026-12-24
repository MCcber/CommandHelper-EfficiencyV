# 盔甲架视口改用 HelixViewport3D，模型源改为自解析的 geo.json

> 状态（2026-12-24 按实现同步）：视口已由 `HelixToolkit.Wpf.SharpDX` 的 `Viewport3DX` 实现（标题仍保留原 ADR 决策名）；下方与原实现不符的光照、视角立方体与相机输入条款已按当前实现更新，迁移细节见 `PreviewRendering.md`。同日进一步抽取通用 `PreviewAssembly` 与 `PreviewViewport`，盔甲架语义留在 `ModelScene` / `ModelViewport`，见 [ADR 0008](0008-generic-preview-assembly-and-viewport.md)。

现有预览把盔甲架的 597 行 (`ArmorStandView.xaml:1916-2513`) 网格、六个轴心、六个手搓圆锥 Gizmo 与四态相机全部写死在 XAML 与 ViewModel 里，模型无法替换、也无法给展示实体复用。我们决定把视口换成 Helix 的 3D 视口控件（当前实现为 `HelixToolkit.Wpf.SharpDX` 的 `Viewport3DX`；标题保留原 ADR 决策名），把盔甲架几何迁出 XAML，改由运行期解析一份 geo.json 模型源生成 Model3D，并用一张"部位 → 骨骼"映射表把姿态绑到骨骼上。选 geo.json 而不是 obj/stl，是因为它保留骨骼、立方体语义、UV 与轴心——这些正是姿态编辑与将来的仿射变换要操作的对象；而 obj 丢失轴心、stl 没有 UV，两者都会把模型压成不可分组的三角面。

## Considered Options

- **继续手写网格**：改动最小，但模型不可替换，展示实体也无法复用这套视口。
- **Blockbench 导出 obj/stl 交给 Helix 导入**：丢骨骼与轴心，stl 无 UV；`.gitignore:78` 还全局忽略 `*.obj`，资产无法正常入库。
- **自建完整 3D 层**：等于重写 Helix 已有的相机、光照、拾取与视图立方体。

## Consequences

- 新增 geo.json 解析层与"部位 → 骨骼"映射契约；模型缺失或结构不符必须显式报错，不许静默降级。
- 右上角手搓 Gizmo 删除，改用 `ShowViewCube` + `ShowCoordinateSystem`。
- 只保留两种相机：Watch（注视，绕固定包围盒中心）与 Free（自由视角，原地转头 + 移动）；第三人称与过肩视角连同界面按钮、图标和预设一并删除。旋转与滚轮缩放都由视口自己算：右击拖拽锚定包围盒中心、俯仰锁在 ±90° 共 180°；滚轮缩放离注视点距离限制在 0.5..12 格（挂室内小景时上限放宽到 48 格）、每格恒定 0.25 格（线性不衰减，到边界停住）；`PreviewMouseWheel` 在隧道阶段接管所有滚轮事件（含带修饰键的），并设置 `IsZoomEnabled=false`，不再把滚轮手势交给 Helix。透视投影对齐 Blockbench 归一化预设：垂直 FOV 45°（按视口宽高比换算成 WPF 的水平 FOV）、默认机位 [-2.5, 2, -2.5]（模型空间，正面 -Z）经朝向旋转换算到世界 [2.5, 2, -2.5]、近裁 1/16、远裁 30000/16。
- 预览光照不使用 Helix 头灯：`ModelLighting` 只生成 `DirectionalLight3D` / `PointLight3D`，不生成 `AmbientLight3D`。六盏 ±X/±Y/±Z 平行灯承担底光（满强度面明暗为顶 1.0 / 底 0.5 / 正背 0.8 / 左右 0.6；关闭自然光时改为六向各 0.08 极暗底光），原环境光份额 0.4 已折入灯强——HelixToolkit 的 BlinnPhong 环境光为加色且不乘漫反射贴图，会产生灰雾，受光 `PhongMaterial` 的 `AmbientColor` 因此为黑。挂小景且自然光开启时，主视口以 `DaylightModelBaseScale=0.45` 缩放六向灯，叠加 `PreviewStage.CreateLights(0.35)` 暖色点光与四类灯具的正面反弹平行补光（`DaylightModelBounceScale=0.75`，关闭自然光时为 1）。
- 视口统一 Y 向上，模型正面在场景根节点绕 Y 转 -90° 到 +X 水平正对（世界单位与朝向约定见 ADR 0003）；右下角视角立方体与坐标轴改用 `Viewport3DX` 内置控件（`ShowViewCube` / `ShowCoordinateSystem`），自由视角时隐藏视角立方体；不再有自定义四侧标签或灰色圆环。
- 解析器不设版本门禁：按文件内容解析，不按 `format_version` 拒绝，用户可替换成模组的盔甲架模型。
- 2026-12-24 通用化（ADR 0008）：装配层抽为 `PreviewAssembly`、视口抽为 `PreviewViewport.xaml(.cs)`，盔甲架适配为 `ModelScene : PreviewAssembly` 与无独立 XAML 的 `ModelViewport : PreviewViewport`；原 `CBHK/CustomControl/ThreeD/ModelViewport.xaml(.cs)` 已删除，`ArmorStandView.xaml` 的绑定名与行为保持不变。
