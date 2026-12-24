using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Geo;
using CBHK.Model.Preview;
using System;
using System.Collections.Immutable;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 盔甲架预览素材：模型、架体贴图与盔甲渲染器。资源路径与读取都收在这里，
    /// 视图模型只拿结果往场景上挂、往提示区写。
    /// </summary>
    public sealed class ArmorStandPreviewAssets
    {
        #region Property
        /// <summary>盔甲渲染资源包（模型 + attachable + 图集）的根目录。</summary>
        public static string EquipmentRendererDirectory =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resource", "Common", "ArmorStandEquipmentRenderer");

        /// <summary>人形盔甲层的纹饰遮罩目录：64×32，按纹饰材质着色后叠在盔甲外面。</summary>
        public static string TrimEntityDirectory =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resource", "Common", "Image", "Trims", "entity");
        #endregion

        #region Field
        /// <summary>
        /// 架体图集的目录前缀：给 armor_stand.geo.json 的 64×64 UV 布局用，木头与石质底盘都在同一张图里。
        /// 文件名按版本选：1.18 起是新木纹+新石纹，1.14–1.17 是新木纹+旧石纹，更早是旧木纹+旧石纹。
        /// </summary>
        public const string StandTextureDirectory = @"Resource\Common\ArmorStandEquipmentRenderer\textures\entity\";

        /// <summary>装备与纹饰的渲染器。资源包缺失时是 <c>null</c>，视口只显示裸架体。</summary>
        private ArmorRenderer armorRenderer;
        #endregion

        /// <summary>当前渲染器；没读成或没读过时为 <c>null</c>。</summary>
        public ArmorRenderer Renderer => armorRenderer;

        #region 方法
        /// <summary>
        /// 读当前版本的架体贴图做成材质。缺版本图时退回现代档，再缺退回旧位置；都没有就返回 <c>null</c>（场景退回纯灰），
        /// 并把期望路径写进 <paramref name="note"/>。
        /// </summary>
        public static HelixToolkit.Wpf.SharpDX.Material LoadStandMaterial(string version, out string note)
        {
            note = "";
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string style = ArmorStandTextureSet.FileNameFor(version);
            string[] candidates =
            [
                StandTextureDirectory + style,
                StandTextureDirectory + ArmorStandTextureSet.Modern,
                @"Resource\Configs\ArmorStand\Textures\" + style,
                @"Resource\Configs\ArmorStand\Textures\armor_stand",
            ];
            foreach (string relative in candidates)
            {
                BitmapSource image = ArmorTextureLoader.TryLoad(Path.Combine(baseDirectory, relative));
                if (image is not null)
                {
                    return SharpDxPreviewFactory.CreateLitMaterial(image);
                }
            }

            note = "缺少预览模型贴图：" + StandTextureDirectory + style + ".png（版本 " + version + "）";
            return null;
        }

        /// <summary>按资源包的优先顺序找架体模型并解析。失败时 error 是一句可直接显示的提示。</summary>
        public static bool TryLoadModel(out GeoModel model, out string relative, out string error)
        {
            model = null;
            error = "";
            const string Packed = @"Resource\Common\ArmorStandEquipmentRenderer\models\entity\armor_stand.geo.json";
            const string Legacy = @"Resource\Configs\ArmorStand\Model\armor_stand.geo.json";
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            relative = File.Exists(Path.Combine(baseDirectory, Packed)) ? Packed : Legacy;
            string path = Path.Combine(baseDirectory, relative);
            if (!File.Exists(path))
            {
                error = "缺少预览模型：" + Packed + "；回退路径也不存在：" + Legacy;
                return false;
            }

            if (!GeoModelParser.TryParse(File.ReadAllText(path), out model, out string parseError))
            {
                error = "预览模型解析失败：" + parseError;
                model = null;
                return false;
            }
            return true;
        }

        /// <summary>读盔甲渲染包。失败时 note 是原因，渲染器置空。</summary>
        public bool TryCreateRenderer(out string note)
        {
            armorRenderer = null;
            if (!ArmorRenderer.TryCreate(EquipmentRendererDirectory, TrimEntityDirectory,
                    out ArmorRenderer created, out string error))
            {
                note = error;
                return false;
            }

            armorRenderer = created;
            note = string.Join("；", created.Notes);
            return true;
        }

        /// <summary>用当前渲染器合成四个槽位的盔甲件。没有渲染器时返回空。</summary>
        public ImmutableArray<ArmorPiece> BuildArmor(EquipmentState equipment, TrimState trims, TrimSyntax syntax, out ImmutableArray<string> notes)
        {
            if (armorRenderer is null)
            {
                notes = ImmutableArray<string>.Empty;
                return ImmutableArray<ArmorPiece>.Empty;
            }
            return armorRenderer.Build(equipment, trims, syntax, out notes);
        }
        #endregion
    }
}