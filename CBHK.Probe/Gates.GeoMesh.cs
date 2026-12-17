using System;
using System.Windows;
using System.Windows.Media.Media3D;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Preview;
using CBHK.Utility.Data;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 04：geo.json → Helix 网格。钉住单位（像素→方块）、三角绕序与法线同向、
        /// 两种 UV 的面矩形、mirror / inflate、骨链折叠。目录见 .scratch/armor-stand-rework/issues/04-model-to-3d.md。
        /// </summary>
        public static int GeoModelMesh()
        {
            Checks checks = new();

            #region 夹具 a：标准盔甲架

            GeoMeshSet set = GeoMeshBuilder.Build(GeoModelParser.Parse(ArmorStandFixtures.ArmorStand));
            checks.That(set.Bones.Length == 7, "七个骨骼各一份网格", "count=" + set.Bones.Length);

            GeoBoneMesh head = set.Find("head");
            checks.That(head is not null && head.Geometry.Positions.Count == 24 && head.Geometry.TriangleIndices.Count == 36,
                "一个立方体六个面 = 24 顶点 / 36 索引",
                head is null ? "缺 head" : head.Geometry.Positions.Count + "/" + head.Geometry.TriangleIndices.Count);
            checks.That(head is not null && head.Pivot == new Point3D(0, 19.0 / 16, 0), "轴心换算成方块");
            checks.That(head is not null
                && Near(head.Bounds.X, -0.125) && Near(head.Bounds.Y, 19.0 / 16)
                && Near(head.Bounds.SizeX, 0.25) && Near(head.Bounds.SizeY, 0.5) && Near(head.Bounds.SizeZ, 0.25),
                "头的包围盒按 1/16 换算", head is null ? "" : head.Bounds.ToString());
            checks.That(Near(set.Bounds.Y, 0) && Near(set.Bounds.SizeY, 27.0 / 16),
                "整机高 27 像素 = 1.6875 方块", set.Bounds.ToString());
            checks.That(set.Diagnostics.IsDefaultOrEmpty, "标准夹具没有构建提示", Join(set.Diagnostics));

            MeshGeometry3D geometry = head.Geometry;
            bool unitNormals = geometry.Normals.Count == 24;
            foreach (Vector3D normal in geometry.Normals)
            {
                if (!Near(normal.Length, 1))
                {
                    unitNormals = false;
                }
            }
            checks.That(unitNormals, "每个顶点都有单位法线", "count=" + geometry.Normals.Count);

            int flipped = 0;
            for (int index = 0; index < geometry.TriangleIndices.Count; index += 3)
            {
                Point3D a = geometry.Positions[geometry.TriangleIndices[index]];
                Point3D b = geometry.Positions[geometry.TriangleIndices[index + 1]];
                Point3D c = geometry.Positions[geometry.TriangleIndices[index + 2]];
                Vector3D computed = Vector3D.CrossProduct(b - a, c - a);
                if (computed.LengthSquared < 1e-18)
                {
                    continue;
                }
                computed.Normalize();
                if (Vector3D.DotProduct(computed, geometry.Normals[geometry.TriangleIndices[index]]) < 0.9)
                {
                    flipped++;
                }
            }
            checks.That(flipped == 0, "三角绕序与外法线同向（MeshBuilder 按绕序算法线）", "flipped=" + flipped);

            // 头的 north 面：盒式 UV 起于 [0,0]，尺寸 4×8×4 → north 面矩形 (4,4,4,8) 像素。
            // 站在北面外侧看，u 朝西（-X）；贴图坐标直接抄矩形的行号（WPF 的贴图原点也在左上，
            // 探针 --uv-axis 用楔形图验证过），第 4~12 行就是 4/64 ~ 12/64。四个角一并钉死。
            Point uvTopEast = FindUv(geometry, new Vector3D(0, 0, -1), new Point3D(0.125, 1.6875, -0.125));
            Point uvTopWest = FindUv(geometry, new Vector3D(0, 0, -1), new Point3D(-0.125, 1.6875, -0.125));
            Point uvBottomEast = FindUv(geometry, new Vector3D(0, 0, -1), new Point3D(0.125, 1.1875, -0.125));
            Point uvBottomWest = FindUv(geometry, new Vector3D(0, 0, -1), new Point3D(-0.125, 1.1875, -0.125));
            checks.That(Near(uvTopEast.X, 4.0 / 64) && Near(uvTopEast.Y, 4.0 / 64)
                && Near(uvTopWest.X, 8.0 / 64) && Near(uvBottomWest.Y, 12.0 / 64)
                && Near(uvBottomEast.X, 4.0 / 64) && Near(uvBottomEast.Y, 12.0 / 64),
                "north 面的 u 朝西、v 朝下（原点在左上），四个角都对上",
                uvTopEast + " / " + uvTopWest + " / " + uvBottomEast + " / " + uvBottomWest);

            // 换算回图集：v 乘回图集高度必须正好是 north 矩形的行号。
            // 这一条是给"V 轴要不要翻"留的：翻过就会落到另一条带上，而图集是按部位分带的，
            // 症状是每个面都在取别的部位的纹样（看着像贴图花了，不像上下颠倒）。
            double atlasRow = uvTopEast.Y * 64;
            checks.That(Near(atlasRow, 4.0), "v 乘回图集高度是第 4 行（与 north 矩形上沿同源，没有多翻）",
                "row=" + atlasRow);

            #endregion

            #region mirror 与 inflate

            const string plainCube =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},
                "bones":[{"name":"cube","cubes":[{"origin":[0,0,0],"size":[2,2,2],"uv":[0,0]}]}]}]}
                """;
            const string mirroredCube =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},
                "bones":[{"name":"cube","cubes":[{"origin":[0,0,0],"size":[2,2,2],"uv":[0,0],"mirror":true}]}]}]}
                """;
            const string inflatedCube =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},
                "bones":[{"name":"cube","cubes":[{"origin":[0,0,0],"size":[2,2,2],"uv":[0,0],"inflate":0.5}]}]}]}
                """;

            GeoBoneMesh plain = GeoMeshBuilder.Build(GeoModelParser.Parse(plainCube)).Find("cube");
            GeoBoneMesh mirrored = GeoMeshBuilder.Build(GeoModelParser.Parse(mirroredCube)).Find("cube");
            checks.That(Near(plain.Bounds.X, -2.0 / 16) && Near(plain.Bounds.X + plain.Bounds.SizeX, 0),
                "Bedrock 的 X 区间取反：origin[0,0,0] 的立方体落在 -2..0 像素（Blockbench 的导入约定）", plain.Bounds.ToString());
            Point plainUv = FindUv(plain.Geometry, new Vector3D(0, 0, -1), new Point3D(0, 0, 0));
            Point mirroredUv = FindUv(mirrored.Geometry, new Vector3D(0, 0, -1), new Point3D(0, 0, 0));
            checks.That(Near(plainUv.X, 2.0 / 64) && Near(mirroredUv.X, 4.0 / 64),
                "mirror 把 north 面的贴图左右翻（u 反过来）", plainUv + " → " + mirroredUv);
            Point plainEastUv = FindUv(plain.Geometry, new Vector3D(1, 0, 0), new Point3D(0, 0, 0));
            Point mirroredEastUv = FindUv(mirrored.Geometry, new Vector3D(1, 0, 0), new Point3D(0, 0, 0));
            Point plainWestUv = FindUv(plain.Geometry, new Vector3D(-1, 0, 0), new Point3D(-0.125, 0, 0));
            Point mirroredWestUv = FindUv(mirrored.Geometry, new Vector3D(-1, 0, 0), new Point3D(-0.125, 0, 0));
            checks.That(Near(plainEastUv.X, 2.0 / 64) && Near(mirroredEastUv.X, 4.0 / 64)
                && Near(plainWestUv.X, 4.0 / 64) && Near(mirroredWestUv.X, 2.0 / 64),
                "mirror 的盒式 UV 对调东西两条矩形（Blockbench 的 mirror_uv）",
                plainEastUv + " / " + mirroredEastUv + " / " + plainWestUv + " / " + mirroredWestUv);
            checks.That(Near(plain.Bounds.SizeX, mirrored.Bounds.SizeX) && Near(plain.Bounds.SizeX, 2.0 / 16),
                "mirror 不改包围盒", mirrored.Bounds.ToString());

            const string boneMirroredCube =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},
                "bones":[{"name":"cube","mirror":true,"cubes":[{"origin":[0,0,0],"size":[2,2,2],"uv":[0,0]}]}]}]}
                """;
            GeoBoneMesh boneMirrored = GeoMeshBuilder.Build(GeoModelParser.Parse(boneMirroredCube)).Find("cube");
            Point boneMirroredUv = FindUv(boneMirrored.Geometry, new Vector3D(1, 0, 0), new Point3D(0, 0, 0));
            checks.That(Near(boneMirroredUv.X, 4.0 / 64),
                "骨骼上的 mirror 是立方体的默认值：没写 mirror 的立方体继承它", boneMirroredUv.ToString());

            GeoBoneMesh inflated = GeoMeshBuilder.Build(GeoModelParser.Parse(inflatedCube)).Find("cube");
            checks.That(Near(inflated.Bounds.X, -2.5 / 16) && Near(inflated.Bounds.SizeX, 3.0 / 16),
                "inflate 向六个方向各胀 0.5 像素", inflated.Bounds.ToString());

            #endregion

            #region 逐面 UV 与 uv_size

            GeoMeshSet variant = GeoMeshBuilder.Build(GeoModelParser.Parse(ArmorStandFixtures.Variant));
            checks.That(variant.Diagnostics.IsDefaultOrEmpty, "变体夹具没有构建提示", Join(variant.Diagnostics));

            // 变体的 body 骨骼带 2.5° 旋转，顶点已被转过，不适合反查坐标；
            // 两种 UV 各用一个不旋转的单立方体来钉。
            const string perFaceCube =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},
                "bones":[{"name":"cube","cubes":[{"origin":[0,0,0],"size":[12,2,3],
                "uv":{"north":{"uv":[0,0],"uv_size":[12,2]},"south":{"uv":[24,0],"uv_size":[12,2]},
                "east":{"uv":[12,0],"uv_size":[3,2]},"west":{"uv":[15,0],"uv_size":[3,2]},
                "up":{"uv":[12,2],"uv_size":[12,3]},"down":{"uv":[0,2],"uv_size":[12,3]}}}]}]}]}
                """;
            MeshGeometry3D faceMapped = GeoMeshBuilder.Build(GeoModelParser.Parse(perFaceCube)).Find("cube").Geometry;
            Point faceUv = FindUv(faceMapped, new Vector3D(0, 0, -1), new Point3D(-0.75, 0, 0));
            checks.That(Near(faceUv.X, 12.0 / 64) && Near(faceUv.Y, 2.0 / 64),
                "逐面 UV 按面自己的矩形映射（north 的 (0,0,12,2)，西南下角落在矩形右上）", faceUv.ToString());

            const string sizedCube =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},
                "bones":[{"name":"cube","cubes":[{"origin":[0,0,0],"size":[12,3,3],"uv":[0,24],"uv_size":[12,3]}]}]}]}
                """;
            MeshGeometry3D sized = GeoMeshBuilder.Build(GeoModelParser.Parse(sizedCube)).Find("cube").Geometry;
            Point sizedSouthWest = FindUv(sized, new Vector3D(0, 0, -1), new Point3D(-0.75, 0, 0));
            Point sizedTopEast = FindUv(sized, new Vector3D(0, 0, -1), new Point3D(0, 3.0 / 16, 0));
            // 自然展开宽度是 2w+2d = 30（不是 w+2d = 18），所以 12 像素的 uv_size 把整块压到 0.4 倍：
            // north 的 u 从 0+d*0.4 = 1.2 起、宽 12*0.4 = 4.8。纵向本来就不用改（高度仍是 h+d）。
            checks.That(Near(sizedTopEast.X, 1.2 / 64) && Near(sizedTopEast.Y, 25.5 / 64)
                && Near(sizedSouthWest.X, 6.0 / 64) && Near(sizedSouthWest.Y, 27.0 / 64),
                "盒式 UV 给了 uv_size 时整块展开图按比例拉伸",
                sizedTopEast + " / " + sizedSouthWest);

            #endregion

            #region 骨链折叠

            const string boneChain =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},
                "bones":[{"name":"root","pivot":[0,0,0],"rotation":[0,90,0]},
                {"name":"child","parent":"root","pivot":[0,0,0],
                "cubes":[{"origin":[0,0,0],"size":[16,1,1],"uv":[0,0]}]}]}]}
                """;
            GeoMeshSet chain = GeoMeshBuilder.Build(GeoModelParser.Parse(boneChain));
            GeoBoneMesh child = chain.Find("child");
            checks.That(child is not null && Near(child.Bounds.SizeX, 1.0 / 16) && Near(child.Bounds.SizeZ, 1.0)
                && Near(child.Bounds.Z, -1),
                "父骨骼绕 Y 转 90° 会折进子骨骼的顶点", child is null ? "" : child.Bounds.ToString());

            const string rotatedCube =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},
                "bones":[{"name":"rotated","cubes":[{"origin":[0,0,0],"size":[16,1,1],"pivot":[8,0,0],"rotation":[0,90,0],"uv":[0,0]}]}]}]}
                """;
            GeoBoneMesh rotated = GeoMeshBuilder.Build(GeoModelParser.Parse(rotatedCube)).Find("rotated");
            checks.That(rotated is not null
                && Near(rotated.Bounds.X, -9.0 / 16) && Near(rotated.Bounds.Y, 0)
                && Near(rotated.Bounds.Z, -8.0 / 16)
                && Near(rotated.Bounds.SizeX, 1.0 / 16) && Near(rotated.Bounds.SizeY, 1.0 / 16) && Near(rotated.Bounds.SizeZ, 1.0),
                "立方体自身的 rotation 绕 pivot 转（与骨骼旋转叠乘）", rotated is null ? "" : rotated.Bounds.ToString());

            const string brokenParent =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},
                "bones":[{"name":"child","parent":"ghost","cubes":[{"origin":[0,0,0],"size":[2,2,2],"uv":[0,0]}]}]}]}
                """;
            GeoMeshSet orphan = GeoMeshBuilder.Build(GeoModelParser.Parse(brokenParent));
            checks.That(GeoLineContains(orphan.Diagnostics, "不存在"), "parent 指向不存在的骨骼要报出来", Join(orphan.Diagnostics));
            checks.That(orphan.Find("child").HasGeometry, "报归报，几何照样按根骨骼画出来");

            const string cyclic =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},
                "bones":[{"name":"a","parent":"b","cubes":[{"origin":[0,0,0],"size":[2,2,2],"uv":[0,0]}]},
                {"name":"b","parent":"a","cubes":[]}]}]}
                """;
            GeoMeshSet loop = GeoMeshBuilder.Build(GeoModelParser.Parse(cyclic));
            checks.That(GeoLineContains(loop.Diagnostics, "环"), "父链成环只报告不死循环", Join(loop.Diagnostics));

            #endregion

            #region 缺东西时的行为

            const string noTexture =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"bones":[
                {"name":"cube","cubes":[{"origin":[0,0,0],"size":[2,2,2],"uv":[0,0]}]}]}]}
                """;
            GeoMeshSet bare = GeoMeshBuilder.Build(GeoModelParser.Parse(noTexture));
            checks.That(bare.HasTextureSize && bare.TextureWidth == 64 && bare.TextureHeight == 64,
                "缺图集尺寸按 64×64 估算，仍有可用 UV");
            checks.That(GeoLineContains(bare.Diagnostics, "图集"), "缺图集尺寸要写明", Join(bare.Diagnostics));

            const string noBones =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},"bones":[]}]}
                """;
            GeoMeshSet empty = GeoMeshBuilder.Build(GeoModelParser.Parse(noBones));
            checks.That(empty.Bones.IsEmpty && GeoLineContains(empty.Diagnostics, "骨骼"),
                "没有骨骼时给空集合与一条说明", Join(empty.Diagnostics));
            checks.That(empty.Bounds.IsEmpty, "空集合的包围盒是空");

            #endregion

            #region 交给 Helix 的节点

            GeometryModel3D model = null;
            ModelVisual3D visual = head.CreateVisual(new DiffuseMaterial(System.Windows.Media.Brushes.Gray));
            model = visual.Content as GeometryModel3D;
            checks.That(model is not null && ReferenceEquals(model.Geometry, geometry) && model.BackMaterial == model.Material,
                "CreateVisual 产出的节点直接可挂进 HelixViewport3D.Children，正反面同材质");
            checks.That(head.Geometry.IsFrozen, "网格已冻结：摆姿只换变换，不再重建几何");

            #endregion

            return checks.Finish("geo-model-mesh");
        }

        /// <summary>
        /// 04：部位 → 骨骼。钉住名字归一化、别名、按声明顺序顶替、剩下的骨骼与被落下的部位都要有提示。
        /// </summary>
        public static int ArmorStandBinding()
        {
            Checks checks = new();

            #region 标准模型：六个部位都靠名字对上

            GeoMeshSet standard = GeoMeshBuilder.Build(GeoModelParser.Parse(ArmorStandFixtures.ArmorStand));
            ArmorStandPartBinding binding = ArmorStandPartBinding.Bind(standard);
            checks.That(binding.IsComplete, "六个部位全部绑上骨骼", Join(binding.Notes));
            checks.That(binding[ArmorStandPart.Head].BoneName == "head" && binding[ArmorStandPart.Head].IsExact,
                "头绑到 head");
            checks.That(binding[ArmorStandPart.LeftArm].BoneName == "left_arm" && binding[ArmorStandPart.LeftArm].IsExact,
                "左臂绑到 left_arm");
            checks.That(binding[ArmorStandPart.RightLeg].BoneName == "right_leg", "右腿绑到 right_leg");
            checks.That(binding.Notes.Length == 0,
                "底盘 base_plate 本来就不参与摆姿，不再为它报「没有对应部位」（其余骨骼都绑上了）", Join(binding.Notes));

            #endregion

            #region 归一化与别名

            const string oddNames =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},"bones":[
                {"name":"HEAD","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"Torso","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"Left_Arm","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"RightArm","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"LEFT_LEG","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"right-leg","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]}]}]}
                """;
            ArmorStandPartBinding loose = ArmorStandPartBinding.Bind(GeoMeshBuilder.Build(GeoModelParser.Parse(oddNames)));
            checks.That(loose.IsComplete, "大小写与下划线随便写也能全绑上", Join(loose.Notes));
            checks.That(loose.Notes.IsDefaultOrEmpty, "六个都靠名字对上，没有顶替也没有多余骨骼", Join(loose.Notes));
            checks.That(loose[ArmorStandPart.Body].BoneName == "Torso", "torso 认成身");
            checks.That(loose[ArmorStandPart.LeftLeg].BoneName == "LEFT_LEG", "归一化后大小写不影响");

            #endregion

            #region 名字全不认识：按声明顺序顶替，并提示

            const string anonymous =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},"bones":[
                {"name":"bone_1","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"bone_2","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"bone_3","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"bone_4","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"bone_5","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"bone_6","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]}]}]}
                """;
            ArmorStandPartBinding fallback = ArmorStandPartBinding.Bind(GeoMeshBuilder.Build(GeoModelParser.Parse(anonymous)));
            checks.That(fallback.IsComplete, "名字全对不上时仍要能渲染", Join(fallback.Notes));
            checks.That(fallback[ArmorStandPart.Head].BoneName == "bone_1"
                && fallback[ArmorStandPart.Body].BoneName == "bone_2"
                && fallback[ArmorStandPart.LeftArm].BoneName == "bone_3"
                && fallback[ArmorStandPart.RightArm].BoneName == "bone_4"
                && fallback[ArmorStandPart.LeftLeg].BoneName == "bone_5"
                && fallback[ArmorStandPart.RightLeg].BoneName == "bone_6",
                "顶替按部位声明顺序对骨骼声明顺序");
            checks.That(!fallback[ArmorStandPart.Head].IsExact, "顶替要标成非精确匹配");
            checks.That(GeoLineContains(fallback.Notes, "声明顺序") && GeoLineContains(fallback.Notes, "bone_3"),
                "顶替的事要写在提示里", Join(fallback.Notes));

            #endregion

            #region 没有几何的空骨骼：不进提示

            const string withAnchor =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},"bones":[
                {"name":"head","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"body","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"left_arm","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"right_arm","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"left_leg","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"right_leg","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"anchor","pivot":[0,0,0]}]}]}
                """;
            ArmorStandPartBinding anchored = ArmorStandPartBinding.Bind(GeoMeshBuilder.Build(GeoModelParser.Parse(withAnchor)));
            checks.That(anchored.IsComplete && anchored.Notes.IsDefaultOrEmpty,
                "没有几何的多余骨骼不冒提示（画不出也动不了的锚点不用告诉用户）", Join(anchored.Notes));

            #endregion

            #region 骨骼不够：缺的部位明说

            const string threeBones =
                """
                {"format_version":"1.12.0","minecraft:geometry":[{"description":{"texture_width":64,"texture_height":64},"bones":[
                {"name":"head","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"body","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]},
                {"name":"left_arm","cubes":[{"origin":[0,0,0],"size":[1,1,1],"uv":[0,0]}]}]}]}
                """;
            ArmorStandPartBinding partial = ArmorStandPartBinding.Bind(GeoMeshBuilder.Build(GeoModelParser.Parse(threeBones)));
            checks.That(!partial.IsComplete, "骨骼不够时不算完整");
            checks.That(partial[ArmorStandPart.RightArm].HasBone == false, "缺的部位没有骨骼");
            checks.That(GeoLineContains(partial.Notes, "右臂") && GeoLineContains(partial.Notes, "不会显示"),
                "缺哪个部位要写清楚", Join(partial.Notes));

            #endregion

            #region 摆姿变换

            System.Collections.Immutable.ImmutableArray<PartPose> rest = ArmorStandPoseTransform.Build(binding, PoseState.Default);
            checks.That(rest.Length == 6, "六个部位各一条变换", "count=" + rest.Length);
            checks.That(rest[0].Part == ArmorStandPart.Head && rest[0].Transform.Value.IsIdentity,
                "零姿态就是单位变换");

            PoseState posed = PoseState.Default.With(ArmorStandPart.Head, new EulerAngles(0, 0, 90));
            PartPose turned = ArmorStandPoseTransform.Build(binding, posed)[0];
            Point3D corner = new(0.125, 1.6875, 0.125);
            Point3D moved = turned.Transform.Transform(corner);
            checks.That(Near(moved.X, -0.5) && Near(moved.Y, 1.3125) && Near(moved.Z, 0.125),
                "绕自身轴心转，不是绕世界原点", moved.ToString());

            PartBinding arm = binding[ArmorStandPart.LeftArm];
            PoseState armBent = PoseState.Default.With(ArmorStandPart.LeftArm, new EulerAngles(90, 0, 0));
            Point3D armBelow = new(arm.Pivot.X, arm.Pivot.Y - 0.25, arm.Pivot.Z);
            Point3D armSwing = ArmorStandPoseTransform.Build(binding, armBent)[2].Transform.Transform(armBelow);
            checks.That(Near(armSwing.X, arm.Pivot.X) && Near(armSwing.Y, arm.Pivot.Y) && Near(armSwing.Z, arm.Pivot.Z + 0.25),
                "X 正角把悬垂的肢体向后摆（与 Java 版一致：X=90 朝后）", armSwing.ToString());

            PartBinding headPart = binding[ArmorStandPart.Head];
            PoseState headTurnedPose = PoseState.Default.With(ArmorStandPart.Head, new EulerAngles(0, 90, 0));
            Point3D headFront = new(headPart.Pivot.X, headPart.Pivot.Y, headPart.Pivot.Z - 0.25);
            Point3D headTurnedPoint = ArmorStandPoseTransform.Build(binding, headTurnedPose)[0].Transform.Transform(headFront);
            checks.That(Near(headTurnedPoint.X, headPart.Pivot.X + 0.25) && Near(headTurnedPoint.Y, headPart.Pivot.Y) && Near(headTurnedPoint.Z, headPart.Pivot.Z),
                "Y 正角把头转向站位自己的右边（与 Java 版一致：Y=90 朝右）", headTurnedPoint.ToString());

            PartPose missing = ArmorStandPoseTransform.Build(partial, posed.With(ArmorStandPart.RightArm, new EulerAngles(10, 20, 30)))[3];
            checks.That(!missing.HasBone && missing.Transform.Value.IsIdentity,
                "没有骨骼的部位给单位变换，不炸");

            #endregion

            return checks.Finish("armor-stand-binding");
        }

        private static bool Near(double left, double right) => Math.Abs(left - right) < 1e-9;

        /// <summary>在某个面上按顶点坐标反查贴图坐标。面用外法线区分——立方体的角是六个面共用的。</summary>
        private static Point FindUv(MeshGeometry3D mesh, Vector3D normal, Point3D corner)
        {
            for (int index = 0; index < mesh.Positions.Count; index++)
            {
                Vector3D stored = mesh.Normals[index];
                if (Vector3D.DotProduct(stored, normal) < 0.999)
                {
                    continue;
                }

                Point3D position = mesh.Positions[index];
                if (Near(position.X, corner.X) && Near(position.Y, corner.Y) && Near(position.Z, corner.Z))
                {
                    return mesh.TextureCoordinates[index];
                }
            }
            return new Point(double.NaN, double.NaN);
        }

        private static (double MinU, double MaxU, double MinV, double MaxV) FaceUvBounds(MeshGeometry3D mesh, Vector3D normal)
        {
            double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
            for (int index = 0; index < mesh.Positions.Count; index++)
            {
                if (Vector3D.DotProduct(mesh.Normals[index], normal) < 0.999)
                {
                    continue;
                }

                Point uv = mesh.TextureCoordinates[index];
                minU = Math.Min(minU, uv.X);
                maxU = Math.Max(maxU, uv.X);
                minV = Math.Min(minV, uv.Y);
                maxV = Math.Max(maxV, uv.Y);
            }
            return (minU, maxU, minV, maxV);
        }
    }
}
