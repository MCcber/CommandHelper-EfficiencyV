using System;
using System.Collections.Generic;
using CBHK.Model.Geo;
using CBHK.Utility.Data;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// geo.json 解析器：两种 UV 都读、未知字段不丢、结构坏文件必须挡住。
        /// 目录约定见 .scratch/armor-stand-rework/issues/03-geo-parser.md，夹具见 10。
        /// </summary>
        public static int GeoModelParse()
        {
            Checks checks = new();

            #region 夹具 a：标准盔甲架

            GeoModel armorStand = GeoModelParser.Parse(ArmorStandFixtures.ArmorStand);
            checks.That(armorStand.FormatVersion == "1.12.0", "读得到 format_version", armorStand.FormatVersion);
            checks.That(armorStand.Identifier == "geometry.armor_stand", "读得到 identifier", armorStand.Identifier);
            checks.That(armorStand.HasTextureSize && armorStand.TextureWidth == 64 && armorStand.TextureHeight == 64,
                "图集尺寸是 64×64");
            checks.That(armorStand.Bones.Length == 7, "七个骨骼一个不少", "count=" + armorStand.Bones.Length);

            GeoBone head = armorStand.FindBone("head");
            checks.That(head is not null && head.Pivot == new GeoVector(0, 19, 0), "head 的轴心读成 (0,19,0)");
            checks.That(head is not null && head.IsRoot, "head 没有 parent，是根骨骼");
            checks.That(armorStand.FindBone("Head") is null, "找骨骼区分大小写，归一化是映射层的事");
            checks.That(head is not null && head.Cubes.Length == 1
                && head.Cubes[0].Origin == new GeoVector(-2, 19, -2)
                && head.Cubes[0].Size == new GeoVector(4, 8, 4),
                "立方体的 origin 是最小角，size 原样读");
            checks.That(head is not null && !head.Cubes[0].UsesPerFaceUv && head.Cubes[0].BoxUv == new GeoUv(0, 0),
                "盒式 uv 读成 [u,v]");
            checks.That(armorStand.Report.IsClean, "干净夹具不该产生解析报告",
                Join(armorStand.Report.Ignored) + " | " + Join(armorStand.Report.Diagnostics));
            checks.That((string)armorStand.Source.SelectToken("minecraft:geometry[0].bones[0].name") == "base_plate",
                "Source 保留原始 JSON，任何路径都能回查");

            #endregion

            #region 夹具 b：mirror / inflate / 逐面 UV / 未知键

            GeoModel variant = GeoModelParser.Parse(ArmorStandFixtures.Variant);
            checks.That(variant.FormatVersion == "1.21.0", "不按 format_version 拒绝文件", variant.FormatVersion);
            checks.That(variant.Bones.Length == 3, "三个骨骼", "count=" + variant.Bones.Length);

            GeoBone body = variant.FindBone("body");
            GeoBone child = variant.FindBone("head");
            checks.That(body is not null && body.IsRoot, "body 是根骨骼");
            checks.That(child is not null && child.Parent == "body" && !child.IsRoot, "head 的 parent 指向 body");
            checks.That(body is not null && body.Rotation == new GeoVector(0, 0, 2.5), "骨骼 rotation 读得到");

            GeoCube box = body.Cubes[0];
            checks.That(box.Mirror && box.HasInflate && box.Inflate == 0.25, "mirror 与 inflate 读得到",
                "mirror=" + box.Mirror + ", inflate=" + box.Inflate);
            checks.That(box.BoxUv == new GeoUv(0, 24) && box.BoxUvSize == new GeoUvSize(12, 3),
                "盒式 uv 连同独立的 uv_size 一起读");
            checks.That(!box.UsesPerFaceUv, "盒式 UV 不许被当成逐面");

            GeoCube perFace = body.Cubes[1];
            checks.That(perFace.UsesPerFaceUv && perFace.FaceUvs.Length == 6, "六个面一个不少",
                "count=" + perFace.FaceUvs.Length);
            GeoFaceUv north = null;
            foreach (GeoFaceUv face in perFace.FaceUvs)
            {
                if (face.Face == "north") { north = face; break; }
            }
            checks.That(north is not null && north.Position == new GeoUv(0, 0) && north.Size == new GeoUvSize(12, 2),
                "逐面 UV 读得到位置与尺寸");
            checks.That(!perFace.HasRotation && !perFace.HasInflate, "没写的字段就是零，不默认塞值");

            checks.That(GeoLineContains(variant.Report.Ignored, "custom_flag")
                && GeoLineContains(variant.Report.Ignored, "未识别"),
                "认不出的骨头字段进报告且原样保留", Join(variant.Report.Ignored));
            checks.That(GeoLineContains(variant.Report.Ignored, "animations")
                && GeoLineContains(variant.Report.Ignored, "particle_effects"),
                "动画与粒子效果记为不参与预览", Join(variant.Report.Ignored));
            checks.That(variant.Report.Diagnostics.IsDefaultOrEmpty, "变体夹具没有生成提示（认不出不等于错）",
                Join(variant.Report.Diagnostics));
            checks.That(!variant.Report.IsClean, "有忽略项时报告不算干净");

            #endregion

            #region 夹具 c：缺 head

            GeoModel noHead = GeoModelParser.Parse(ArmorStandFixtures.MissingHead);
            checks.That(noHead.FindBone("head") is null, "缺 head 时如实返回 null，不编造骨骼");
            checks.That(noHead.Bones.Length == 5 && noHead.FindBone("body") is not null,
                "其余骨骼照样解析", "count=" + noHead.Bones.Length);
            checks.That(noHead.Report.Diagnostics.IsDefaultOrEmpty,
                "业务完整性归映射层（04），解析器不替它报告");

            #endregion

            #region 结构宽容

            GeoModel bare = GeoModelParser.Parse(
                "{\"format_version\":\"1.12.0\",\"minecraft:geometry\":[{\"bones\":[]}],\"custom_root\":true}");
            checks.That(!bare.HasTextureSize && !bare.HasBones, "缺 description、骨骼为空也能解析");
            checks.That(GeoLineContains(bare.Report.Diagnostics, "texture_width"), "缺图集尺寸要记一条说明",
                Join(bare.Report.Diagnostics));
            checks.That(GeoLineContains(bare.Report.Ignored, "custom_root"), "根上的未知键同样进报告",
                Join(bare.Report.Ignored));

            GeoModel single = GeoModelParser.Parse(
                "{\"minecraft:geometry\":{\"description\":{\"texture_width\":64,\"texture_height\":64},\"bones\":[{\"name\":\"body\"}]}}");
            checks.That(single.Bones.Length == 1 && single.FindBone("body") is not null,
                "minecraft:geometry 写成对象（不带数组）也认");
            checks.That(single.FormatVersion.Length == 0, "没有 format_version 就当空串，不报错");

            #endregion

            #region 坏文件

            bool syntaxParsed = GeoModelParser.TryParse(ArmorStandFixtures.Broken, out GeoModel syntaxModel,
                out string syntaxError);
            checks.That(!syntaxParsed && syntaxModel is null && GeoLineContains([syntaxError], "不是合法 JSON"),
                "语法坏文件必须失败并说清原因", syntaxError);

            bool emptyParsed = GeoModelParser.TryParse("   ", out GeoModel emptyModel, out string emptyError);
            checks.That(!emptyParsed && emptyModel is null && GeoLineContains([emptyError], "空的"),
                "空源直接说空", emptyError);

            bool noGeometryParsed = GeoModelParser.TryParse("{\"format_version\":\"1.12.0\"}", out GeoModel noGeometry,
                out string noGeometryError);
            checks.That(!noGeometryParsed && noGeometry is null
                && GeoLineContains([noGeometryError], "minecraft:geometry"),
                "没有 geometry 必须点名", noGeometryError);

            #endregion

            return checks.Finish("geo-model-parse");
        }

        private static string Join(IEnumerable<string> lines) => string.Join(" / ", lines);

        private static bool GeoLineContains(IEnumerable<string> lines, string fragment)
        {
            if (lines is null)
            {
                return false;
            }

            foreach (string line in lines)
            {
                if (line is not null && line.Contains(fragment, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
