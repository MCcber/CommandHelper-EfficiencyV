# 模型源与贴图只随发布包分发，不入仓

默认的 `armor_stand.geo.json` 与它的贴图放在编译目录 `Resource\Configs\ArmorStand\Model` 与 `Textures`，由发布包携带，仓库里不留源文件。装备与纹饰的渲染资源同理：`Resource\Common\ArmorStandEquipmentRenderer`（架体几何、玩家身形的盔甲层几何、attachable 定义、图集）与 `Resource\Common\Image\Trims` 的遮罩也都只随发布包走。这与仓库现有的 `Resource` 约定一致：整棵 `Resource` 树本就不在版本控制里（`git ls-files` 零结果），`vanilla-mcdoc` 与 `Configs` 都靠本地落盘维持。

## Consequences

- 仓库无法重建默认模型：文件丢失后只能从发布包取回。
- 因此解析层必须把"模型缺失"当成显式错误报出来，并指名期望的路径，不许白屏或静默用空模型。
- 用户替换模型的自由度不受影响——运行目录里的文件就是唯一真相，重建不会覆盖它。
- 架体模型有两个来源，顺序是固定的：先找资源包里的 `ArmorStandEquipmentRenderer\models\entity\armor_stand.geo.json`，缺了才退回 `Configs` 那份。优先用资源包自带的架体不是偏好，而是因为它与玩家身形的盔甲层同比例（身体 12–24 像素、头 24–32）；换成别处的架体，盔甲会整体错位。两个来源都不在时，按上一条显式报错并指名期望路径。
