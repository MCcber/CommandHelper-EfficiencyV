# 模型源与贴图只随发布包分发，不入仓

默认的 `armor_stand.geo.json` 与它的贴图放在编译目录 `Resource\Configs\ArmorStand\Model` 与 `Textures`，由发布包携带，仓库里不留源文件。装备与纹饰的渲染资源同理：`Resource\Common\ArmorStandEquipmentRenderer`（架体几何、玩家身形的盔甲层几何、attachable 定义、图集）与 `Resource\Common\Image\Trims` 的遮罩也都只随发布包走。仓库并非整棵 `Resource` 都不入版本控制：随功能发布、体积很小的资源仍会入库（例如烟花预览用的 `Resource\Common\Image\FireworkRocketScene` 三张草方块贴图与 `Resource\Common\Model\FireworkRocket\textures\items\fireworks.png`，编译时复制到输出目录）；而 `vanilla-mcdoc`、`Configs` 与上述重型模型/贴图则靠本地落盘或发布包维持。

## Consequences

- 仓库无法重建默认模型：文件丢失后只能从发布包取回。
- 因此解析层必须把"模型缺失"当成显式错误报出来，并指名期望的路径，不许白屏或静默用空模型。
- 用户替换模型的自由度不受影响——运行目录里的文件就是唯一真相，重建不会覆盖它。
- 架体模型有两个来源，顺序是固定的：先找资源包里的 `ArmorStandEquipmentRenderer\models\entity\armor_stand.geo.json`，缺了才退回 `Configs` 那份。优先用资源包自带的架体不是偏好，而是因为它与玩家身形的盔甲层同比例（身体 12–24 像素、头 24–32）；换成别处的架体，盔甲会整体错位。两个来源都不在时，按上一条显式报错并指名期望路径。
