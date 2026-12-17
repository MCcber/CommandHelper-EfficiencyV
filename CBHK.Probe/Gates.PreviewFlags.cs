using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Geo;
using CBHK.Model.Preview;
using CBHK.Utility.Data;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 视口旗标（m06542）：ShowArms / NoBasePlate / Invisible 按层开关架体（装备照常渲染）、
        /// Small 把架体与装备一起缩成小僵尸的尺寸（成人一半）、Glowing 把可见层投到屏幕求并集，
        /// 在三维视口下面垫一整块纯白外轮廓（各部位交界处连成一片，不再逐块描边留白缝）。
        /// </summary>
        private static void PreviewFlagsChecks(Checks checks)
        {
            GeoModel geo = GeoModelParser.Parse(ArmorStandFixtures.ArmorStand);
            GeoMeshSet meshes = GeoMeshBuilder.Build(geo);
            ArmorStandPartBinding binding = ArmorStandPartBinding.Bind(meshes);
            Material baseMaterial = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4)));
            ModelScene scene = new(meshes, binding, baseMaterial, geo);

            PartVisual head = scene.Find(ArmorStandPart.Head);
            PartVisual body = scene.Find(ArmorStandPart.Body);
            PartVisual leftArm = scene.Find(ArmorStandPart.LeftArm);
            PartVisual rightArm = scene.Find(ArmorStandPart.RightArm);
            PartVisual leftLeg = scene.Find(ArmorStandPart.LeftLeg);
            PartVisual rightLeg = scene.Find(ArmorStandPart.RightLeg);
            ModelVisual3D restVisual = scene.Root.Children.Count > 6 ? scene.Root.Children[6] as ModelVisual3D : null;
            GeometryModel3D basePlate = restVisual?.Content as GeometryModel3D;

            checks.That(head is not null && body is not null && leftArm is not null && rightArm is not null
                && leftLeg is not null && rightLeg is not null && basePlate is not null,
                "六个部位与底盘都认出来了",
                "部位=" + scene.Parts.Length + " 根子节点=" + scene.Root.Children.Count);

            static bool Visible(GeometryModel3D model)
                => model is not null && model.Material is not null && model.BackMaterial is not null;

            // 默认状态：ModelScene 自己保持旧行为（各层都在），开关由上层下发。
            ModelScene plain = new(meshes, binding, baseMaterial);
            checks.That(plain.Find(ArmorStandPart.Head).Visual.Children.Count == 0,
                "不传模型源的场景不挂描边壳（旧调用方与旧门禁不变）",
                "子节点=" + plain.Find(ArmorStandPart.Head).Visual.Children.Count);
            checks.That(head.Visual.Children.Count == 0 && leftArm.Visual.Children.Count == 0 && restVisual.Children.Count == 0,
                "描边不再往三维树挂壳：传了模型源也只备投影输入，节点子项数与旧行为一致",
                "头=" + head.Visual.Children.Count + " 左臂=" + leftArm.Visual.Children.Count + " 底盘=" + restVisual.Children.Count);
            checks.That(Visible(head.Model) && Visible(leftArm.Model) && Visible(rightArm.Model) && Visible(basePlate),
                "默认场景六个部位与底盘都在（上层未下发开关时与旧行为一致）");

            EntityFlags defaults = EntityFlags.From([]);
            checks.That(!defaults.IsOn("ShowArms") && !defaults.IsOn("NoBasePlate") && !defaults.IsOn("Invisible")
                && !defaults.IsOn("Small") && !defaults.IsOn("Glowing"),
                "默认没勾任何布尔开关：ShowArms 是关的，载入后双臂默认隐藏",
                "ShowArms=" + defaults.IsOn("ShowArms") + " NoBasePlate=" + defaults.IsOn("NoBasePlate")
                    + " Invisible=" + defaults.IsOn("Invisible") + " Small=" + defaults.IsOn("Small")
                    + " Glowing=" + defaults.IsOn("Glowing"));
            StandAppearance defaultLook = StandAppearance.From(defaults);
            checks.That(defaultLook == new StandAppearance(false, true, false, false, false),
                "StandAppearance.From：未勾开关 → 隐藏双臂、保留底盘、不隐身、成人尺寸、不发光",
                defaultLook.ToString());
            EntityFlags everyFlag = EntityFlags.From(EntityFlags.Names);
            checks.That(StandAppearance.From(everyFlag) == new StandAppearance(true, false, true, true, true),
                "StandAppearance.From：全部勾上 → 显示双臂、隐藏底盘、整架隐身、小号、发光",
                StandAppearance.From(everyFlag).ToString());

            #region ShowArms / NoBasePlate / Invisible

            scene.SetAppearance(new StandAppearance(false, true, false, false, false));
            checks.That(leftArm.Model.Material is null && leftArm.Model.BackMaterial is null
                && rightArm.Model.Material is null && rightArm.Model.BackMaterial is null,
                "ShowArms 未勾：双臂的材质与背材质都撤掉，不画",
                "左臂=" + (leftArm.Model.Material is null ? "空" : "有") + " 右臂=" + (rightArm.Model.Material is null ? "空" : "有"));
            checks.That(Visible(head.Model) && Visible(body.Model) && Visible(leftLeg.Model) && Visible(rightLeg.Model) && Visible(basePlate),
                "隐藏双臂时头、身、腿与底盘照旧显示");
            checks.That(scene.Locate(leftArm.Model) is null && ReferenceEquals(scene.Locate(head.Model), head),
                "隐藏的双臂点不中，其他部位仍能命中");

            scene.SetAppearance(new StandAppearance(true, true, false, false, false));
            checks.That(Visible(leftArm.Model) && Visible(rightArm.Model), "勾上 ShowArms：双臂的材质恢复");

            scene.SetAppearance(new StandAppearance(true, false, false, false, false));
            checks.That(basePlate.Material is null && basePlate.BackMaterial is null,
                "勾上 NoBasePlate：底盘的材质与背材质都撤掉，不画");
            checks.That(Visible(head.Model) && Visible(leftArm.Model) && Visible(rightArm.Model) && Visible(body.Model),
                "隐藏底盘时六个部位照旧显示");
            checks.That(scene.Locate(basePlate) is null, "隐藏的底盘点不中");

            scene.SetAppearance(new StandAppearance(true, true, false, false, false));

            #endregion

            #region Invisible 只隐藏架体，装备照常渲染

            Material helmetMaterial = new DiffuseMaterial(Brushes.White);
            ArmorPiece helmet = new(ArmorStandPart.Head, "head", (MeshGeometry3D)head.Model.Geometry, helmetMaterial);
            scene.SetArmor([helmet]);
            GeometryModel3D helmetModel = FindArmorModel(head, helmetMaterial);
            checks.That(helmetModel is not null && scene.ArmorCount == 1, "头盔挂在头节点下面", "盔甲块数=" + scene.ArmorCount);

            scene.SetAppearance(new StandAppearance(true, true, true, false, false));
            bool standHidden = !Visible(head.Model) && !Visible(body.Model) && !Visible(leftArm.Model)
                && !Visible(rightArm.Model) && !Visible(leftLeg.Model) && !Visible(rightLeg.Model) && !Visible(basePlate);
            checks.That(standHidden, "勾上 Invisible：六个部位与底盘全部撤掉材质（整架不画）");
            checks.That(helmetModel is not null && helmetModel.Material is not null
                && head.Visual.Children.Contains(FindArmorVisual(head, helmetModel)),
                "Invisible 只隐藏架体：头盔仍挂在头节点下、材质仍在，装备照常渲染");

            Material highlight = new DiffuseMaterial(Brushes.Orange);
            scene.Highlight(ArmorStandPart.Head, highlight);
            checks.That(head.Model.Material is null && head.Model.BackMaterial is null,
                "Invisible 时选中高亮不会把隐藏的架体重新点亮");

            scene.SetAppearance(new StandAppearance(true, true, false, false, false));
            checks.That(ReferenceEquals(head.Model.Material, highlight) && ReferenceEquals(body.Model.Material, scene.BaseMaterial),
                "重新显示后高亮落回被选中的部位，其他部位回到基础材质",
                "头=" + (ReferenceEquals(head.Model.Material, highlight) ? "高亮" : "未高亮"));
            scene.Highlight(null, null);
            checks.That(ReferenceEquals(head.Model.Material, scene.BaseMaterial), "取消选中：高亮部位回到基础材质");

            scene.Highlight(ArmorStandPart.LeftArm, highlight);
            scene.SetAppearance(new StandAppearance(false, true, false, false, false));
            bool hiddenArmsStayOff = leftArm.Model.Material is null && rightArm.Model.Material is null;
            scene.Highlight(null, null);
            scene.SetAppearance(new StandAppearance(true, true, false, false, false));
            checks.That(hiddenArmsStayOff && ReferenceEquals(leftArm.Model.Material, scene.BaseMaterial),
                "选中被隐藏的双臂也不会把它们点亮，重新显示后回到基础材质");

            Material versionMaterial = new DiffuseMaterial(Brushes.Gray);
            scene.SetAppearance(new StandAppearance(false, true, false, false, false));
            scene.SetStandMaterial(versionMaterial);
            checks.That(ReferenceEquals(head.Model.Material, versionMaterial) && leftArm.Model.Material is null,
                "换图集（版本切换）不会把隐藏的双臂重新点亮",
                "头=" + (ReferenceEquals(head.Model.Material, versionMaterial) ? "新图集" : "旧图集")
                    + " 左臂=" + (leftArm.Model.Material is null ? "空" : "有"));
            scene.SetStandMaterial(baseMaterial);
            scene.SetAppearance(new StandAppearance(true, true, false, false, false));

            #endregion

            #region Small 缩放（小僵尸尺寸 = 成人一半）

            int layoutEvents = 0;
            scene.LayoutChanged += (_, _) => layoutEvents++;
            Rect3D fullBounds = scene.Bounds;
            scene.SetAppearance(StandAppearance.Default with { Small = true });
            Point3D scaledUnit = scene.Root.Transform.Transform(new Point3D(0, 1, 0));
            Rect3D smallBounds = scene.Bounds;

            checks.That(CloseTo(ModelScene.SmallScale, 0.5, 1e-12) && CloseTo(scene.Scale, 0.5, 1e-12)
                && CloseTo(scaledUnit.X, 0, 1e-9) && CloseTo(scaledUnit.Y, 0.5, 1e-9) && CloseTo(scaledUnit.Z, 0, 1e-9),
                "Small：根变换把 (0,1,0) 缩到 (0,0.5,0)（小僵尸是成人的一半）",
                "缩放=" + scene.Scale.ToString("0.###") + " 点=" + scaledUnit.ToString());
            checks.That(LayoutChangedBounds(smallBounds, fullBounds) && layoutEvents == 1,
                "Small：场景包围盒跟着缩成一半（架体与已挂的盔甲一起缩），并通知视口重算旋转环",
                "成人高=" + fullBounds.SizeY.ToString("0.####") + " 小号高=" + smallBounds.SizeY.ToString("0.####")
                    + " 通知=" + layoutEvents + " 盔甲块数=" + scene.ArmorCount);

            scene.SetAppearance(StandAppearance.Default with { Small = true });
            checks.That(layoutEvents == 1, "尺寸没变不重复通知", "通知=" + layoutEvents);
            scene.SetAppearance(StandAppearance.Default);
            checks.That(layoutEvents == 2 && CloseTo(scene.Bounds.SizeY, fullBounds.SizeY, 1e-9) && CloseTo(scene.Scale, 1.0, 1e-12),
                "取消 Small：根变换与包围盒回到成人尺寸", "高=" + scene.Bounds.SizeY.ToString("0.####") + " 通知=" + layoutEvents);

            #endregion

            #region 投影轮廓（纯函数）

            PerspectiveCamera probeCamera = new()
            {
                Position = new Point3D(0, 0, 5),
                LookDirection = new Vector3D(0, 0, -1),
                UpDirection = new Vector3D(0, 1, 0),
                FieldOfView = 90,
                NearPlaneDistance = 0.1,
                FarPlaneDistance = 100,
            };
            bool projectedOrigin = ModelOutline.TryProject(new Point3D(0, 0, 0), probeCamera, 200, 100, out Point screenOrigin);
            bool projectedRight = ModelOutline.TryProject(new Point3D(1, 0, 0), probeCamera, 200, 100, out Point screenRight);
            bool projectedUp = ModelOutline.TryProject(new Point3D(0, 1, 0), probeCamera, 200, 100, out Point screenUp);
            bool behindRejected = !ModelOutline.TryProject(new Point3D(0, 0, 10), probeCamera, 200, 100, out _);
            bool nearRejected = !ModelOutline.TryProject(new Point3D(0, 0, 4.95), probeCamera, 200, 100, out _);
            checks.That(projectedOrigin && projectedRight && projectedUp && behindRejected && nearRejected
                && CloseTo(screenOrigin.X, 100, 1e-9) && CloseTo(screenOrigin.Y, 50, 1e-9)
                && CloseTo(screenRight.X, 120, 1e-9) && CloseTo(screenRight.Y, 50, 1e-9)
                && CloseTo(screenUp.X, 100, 1e-9) && CloseTo(screenUp.Y, 30, 1e-9),
                "投影公式：水平视场角按宽高比换算、右/上方向与 WPF 透视相机一致；相机背后的点与近裁面内的点被丢掉",
                "原点=" + screenOrigin + " 右=" + screenRight + " 上=" + screenUp);

            Point[] squarePoints = [new(0, 0), new(10, 0), new(10, 10), new(0, 10), new(5, 5), new(5, 0), new(0, 5)];
            Point[] squareHull = ModelOutline.ConvexHull(squarePoints);
            Geometry square = ModelOutline.CreatePolygon(squareHull);
            checks.That(squareHull.Length == 4 && square is not null
                && square.FillContains(new Point(5, 5)) && !square.FillContains(new Point(11, 5))
                && CloseTo(square.Bounds.Left, 0, 1e-9) && CloseTo(square.Bounds.Right, 10, 1e-9) && CloseTo(square.GetArea(), 100, 1e-6),
                "凸包与多边形：去重、去掉内部点与共线点，只留四个角，填充区域正确",
                "凸包点数=" + squareHull.Length + " 面积=" + (square?.GetArea() ?? 0).ToString("0.###"));
            checks.That(ModelOutline.CreatePolygon([new Point(0, 0), new Point(1, 1)]) is null && ModelOutline.Union([]) is null,
                "少于三个点封不成多边形，空集合不成轮廓");

            Geometry leftSquare = ModelOutline.CreatePolygon([new(0, 0), new(10, 0), new(10, 10), new(0, 10)]);
            Geometry rightSquare = ModelOutline.CreatePolygon([new(5, 0), new(15, 0), new(15, 10), new(5, 10)]);
            Geometry merged = ModelOutline.Union([leftSquare, rightSquare]);
            checks.That(merged is not null && CloseTo(merged.Bounds.Left, 0, 1e-6) && CloseTo(merged.Bounds.Right, 15, 1e-6)
                && CloseTo(merged.GetArea(), 150, 1e-3) && merged.FillContains(new Point(7, 5)) && merged.FillContains(new Point(2, 5))
                && merged.FillContains(new Point(13, 5)),
                "几何并集：两块重叠方块并成一块，重叠部分只算一次（面积 150）",
                "面积=" + (merged?.GetArea() ?? 0).ToString("0.###") + " 宽=" + (merged?.Bounds.Width ?? 0).ToString("0.###"));

            #endregion

            #region Glowing 整架统一轮廓

            // 用真实盔甲架模型（躯干四个立方体、分开的双臂/双腿）验证屏幕轮廓的连通与裁层；
            // 简化夹具每根骨骼只有一个方块，手臂在侧视图里会被躯干方块盖住，测不出统一轮廓。
            bool outlineModelLoaded = ArmorStandPreviewAssets.TryLoadModel(out GeoModel outlineModel, out _, out _);
            checks.That(outlineModelLoaded && outlineModel is not null, "统一轮廓：读得到真实盔甲架模型");
            GeoMeshSet outlineMeshes = GeoMeshBuilder.Build(outlineModel);
            ArmorStandPartBinding outlineBinding = ArmorStandPartBinding.Bind(outlineMeshes);
            ModelScene outlineScene = new(outlineMeshes, outlineBinding, baseMaterial, outlineModel);
            PerspectiveCamera outlineCamera = new();
            ModelCameraPresets.ApplyLens(outlineCamera, 520, 620);
            ModelCameraPresets.For(ModelCameraMode.Watch, outlineScene.Bounds).ApplyTo(outlineCamera);

            int outlineEvents = 0;
            outlineScene.OutlineChanged += (_, _) => outlineEvents++;
            outlineScene.SetAppearance(StandAppearance.Default);
            checks.That(outlineScene.BuildOutline(outlineCamera, 520, 620) is null,
                "没勾 Glowing：不算轮廓（视口的白色底层隐藏）");
            checks.That(outlineScene.BuildOutline(outlineCamera, 0, 620) is null && outlineScene.BuildOutline(null, 520, 620) is null,
                "还没尺寸或没有相机时不算轮廓");

            int beforeGlowEvents = outlineEvents;
            outlineScene.SetAppearance(StandAppearance.Default with { Glowing = true });
            Geometry fullOutline = outlineScene.BuildOutline(outlineCamera, 520, 620);
            checks.That(fullOutline is not null && outlineEvents == beforeGlowEvents + 1,
                "勾上 Glowing：算出轮廓并通知视口重算一次",
                "通知=" + (outlineEvents - beforeGlowEvents));
            if (fullOutline is not null)
            {
                Rect fullRect = fullOutline.Bounds;
                double fullArea = fullOutline.GetArea();
                bool headInside = ModelOutline.TryProject(new Point3D(0, 27.0 / 16, 0), outlineCamera, 520, 620, out Point headPoint);
                bool plateInside = ModelOutline.TryProject(new Point3D(0.3, 0.03, 0.3), outlineCamera, 520, 620, out Point platePoint);
                checks.That(fullRect.Width > 50 && fullRect.Height > 200 && fullRect.Left >= 0 && fullRect.Top >= 0
                    && fullRect.Right <= 520 && fullRect.Bottom <= 620,
                    "整架轮廓是一个落在视口内的填充区域（范围与模型取景一致）",
                    "轮廓=" + fullRect.Left.ToString("0.#") + ".." + fullRect.Right.ToString("0.#") + ", "
                        + fullRect.Top.ToString("0.#") + ".." + fullRect.Bottom.ToString("0.#") + " 面积=" + fullArea.ToString("0"));
                checks.That(headInside && plateInside && fullOutline.FillContains(headPoint) && fullOutline.FillContains(platePoint),
                    "头和底盘都落在这块整架轮廓里：头与肩、腿与底盘由同一块白色连通，不再按骨骼各画一圈");

                // 隐藏双臂：从侧面看，手臂伸到肩/底盘外侧的那一截必须从轮廓里消失，面积变小。
                PerspectiveCamera sideCamera = new();
                ModelCameraPresets.ApplyLens(sideCamera, 520, 620);
                sideCamera.Position = new Point3D(4, 1.0, 0);
                sideCamera.LookDirection = new Vector3D(-4, 0, 0);
                sideCamera.UpDirection = new Vector3D(0, 1, 0);
                Geometry fullSide = outlineScene.BuildOutline(sideCamera, 520, 620);
                outlineScene.SetAppearance(StandAppearance.Default with { Glowing = true, ShowArms = false });
                Geometry noArms = outlineScene.BuildOutline(outlineCamera, 520, 620);
                Geometry noArmsSide = outlineScene.BuildOutline(sideCamera, 520, 620);
                bool armPointProjected = ModelOutline.TryProject(new Point3D(0, 18.0 / 16, 6.8 / 16), sideCamera, 520, 620, out Point armPoint);
                checks.That(armPointProjected && fullSide is not null && noArms is not null && noArmsSide is not null
                    && fullSide.FillContains(armPoint) && !noArmsSide.FillContains(armPoint)
                    && noArms.GetArea() < fullArea - 500,
                    "ShowArms 关闭：手臂那截轮廓消失、整体面积变小；打开时才连进整架轮廓",
                    "全开面积=" + fullArea.ToString("0") + " 隐藏双臂=" + (noArms?.GetArea() ?? 0).ToString("0")
                        + " 手臂点投影=" + armPointProjected + " 全开含=" + (fullSide?.FillContains(armPoint) ?? false)
                        + " 无臂含=" + (noArmsSide?.FillContains(armPoint) ?? false));

                // 隐藏底盘：轮廓底部抬高、面积变小，底盘区域不再被白色覆盖。
                outlineScene.SetAppearance(StandAppearance.Default with { Glowing = true, ShowBasePlate = false });
                Geometry noPlate = outlineScene.BuildOutline(outlineCamera, 520, 620);
                checks.That(noPlate is not null && noPlate.Bounds.Height < fullRect.Height - 2
                    && noPlate.GetArea() < fullArea && !noPlate.FillContains(platePoint),
                    "NoBasePlate：底盘从轮廓里去掉（底部收窄、面积变小、底盘上的点不再被白底覆盖）",
                    "全开高=" + fullRect.Height.ToString("0.#") + " 无底盘高=" + (noPlate?.Bounds.Height ?? 0).ToString("0.#"));

                outlineScene.SetAppearance(new StandAppearance(true, true, true, false, true));
                checks.That(outlineScene.BuildOutline(outlineCamera, 520, 620) is null,
                    "Invisible：架体整架隐藏，轮廓也一起不画（装备仍由三维视口渲染）");

                outlineScene.SetAppearance(StandAppearance.Default with { Glowing = true, Small = true });
                Geometry smallOutline = outlineScene.BuildOutline(outlineCamera, 520, 620);
                double smallArea = smallOutline?.GetArea() ?? 0;
                checks.That(smallOutline is not null && smallOutline.Bounds.Height < fullRect.Height * 0.7
                    && smallOutline.Bounds.Height > fullRect.Height * 0.3 && smallArea < fullArea * 0.6 && smallArea > fullArea * 0.1,
                    "Small：轮廓跟着根缩放一起缩小（小僵尸尺寸），不是只在原地改材质",
                    "成人高=" + fullRect.Height.ToString("0.#") + " 小号高=" + (smallOutline?.Bounds.Height ?? 0).ToString("0.#")
                        + " 面积比=" + (fullArea > 0 ? (smallArea / fullArea).ToString("0.###") : "?"));

                outlineScene.SetAppearance(StandAppearance.Default with { Glowing = true });
                Geometry restOutline = outlineScene.BuildOutline(outlineCamera, 520, 620);
                int beforePoseEvents = outlineEvents;
                PoseState pose = PoseState.Default
                    .With(ArmorStandPart.Head, new EulerAngles(30, 20, 0))
                    .With(ArmorStandPart.LeftArm, new EulerAngles(0, 0, -40))
                    .With(ArmorStandPart.RightArm, new EulerAngles(0, 0, 40))
                    .With(ArmorStandPart.LeftLeg, new EulerAngles(35, 0, 0))
                    .With(ArmorStandPart.RightLeg, new EulerAngles(-35, 0, 0));
                outlineScene.ApplyPose(pose);
                Geometry posedOutline = outlineScene.BuildOutline(outlineCamera, 520, 620);
                double restArea = restOutline?.GetArea() ?? 0;
                double posedArea = posedOutline?.GetArea() ?? 0;
                checks.That(posedOutline is not null && outlineEvents == beforePoseEvents + 1
                    && Math.Abs(posedArea - restArea) > 50 && Math.Abs(posedOutline.Bounds.Width - restOutline.Bounds.Width) > 1,
                    "摆姿之后按新姿态重投轮廓（并通知视口重算）：手臂、腿、头转动后白边仍贴住各部位",
                    "通知=" + (outlineEvents - beforePoseEvents) + " 站姿面积=" + restArea.ToString("0") + " 摆姿面积=" + posedArea.ToString("0"));
                outlineScene.ApplyPose(PoseState.Default);

                int beforeOffEvents = outlineEvents;
                outlineScene.SetAppearance(StandAppearance.Default);
                checks.That(outlineScene.BuildOutline(outlineCamera, 520, 620) is null && outlineEvents == beforeOffEvents + 1,
                    "取消 Glowing：轮廓不再计算（白色底层隐藏），架体照旧显示");
            }

            #endregion

            #region 接线（源码扫描）

            string repositoryRoot = null;
            for (System.IO.DirectoryInfo directory = new(AppDomain.CurrentDomain.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln")))
                {
                    repositoryRoot = directory.FullName;
                    break;
                }
            }
            checks.That(repositoryRoot is not null, "找得到仓库根（源码扫描需要）", repositoryRoot ?? "<未找到>");
            if (repositoryRoot is not null)
            {
                string viewportPath = System.IO.Path.Combine(repositoryRoot, "CBHK", "CustomControl", "ThreeD", "ModelViewport.xaml.cs");
                string viewportXamlPath = System.IO.Path.Combine(repositoryRoot, "CBHK", "CustomControl", "ThreeD", "ModelViewport.xaml");
                string viewModelPath = System.IO.Path.Combine(repositoryRoot, "CBHK", "ViewModel", "Generator", "ArmorStandViewModel.cs");
                string modelScenePath = System.IO.Path.Combine(repositoryRoot, "CBHK", "Model", "Preview", "ModelScene.cs");
                string viewportSource = System.IO.File.ReadAllText(viewportPath);
                checks.That(viewportSource.Contains("Scene?.Highlight(part, HighlightMaterial)")
                    && viewportSource.Contains("attachedScene.LayoutChanged -= OnSceneLayoutChanged")
                    && viewportSource.Contains("attachedScene.LayoutChanged += OnSceneLayoutChanged"),
                    "视口：高亮交给场景统一管（隐藏层不会被点亮），并监听场景尺寸变化");
                checks.That(viewportSource.Contains("private void OnSceneLayoutChanged(object sender, EventArgs e)")
                    && Regex.IsMatch(viewportSource, @"if\s*\(selected is not null\)\s*\{\s*RebuildRings\(\);\s*\}"),
                    "视口：场景换尺寸时选中状态下的旋转环按新包围盒重算");
                checks.That(viewportSource.Contains("attachedScene.OutlineChanged -= OnSceneOutlineChanged")
                    && viewportSource.Contains("attachedScene.OutlineChanged += OnSceneOutlineChanged")
                    && viewportSource.Contains("OutlinePath.Data = geometry")
                    && viewportSource.Contains("CompositionTarget.Rendering -= OnFrameRendering")
                    && viewportSource.Contains("CompositionTarget.Rendering += OnFrameRendering"),
                    "视口：监听场景轮廓变化与相机变化，标脏后在 CompositionTarget.Rendering 里每帧最多重算一次并写到二维底层");

                string viewportXaml = System.IO.File.ReadAllText(viewportXamlPath);
                checks.That(viewportXaml.Contains("x:Name=\"OutlinePath\"") && viewportXaml.Contains("Fill=\"White\"")
                    && viewportXaml.Contains("Background=\"Transparent\"") && viewportXaml.Contains("IsHitTestVisible=\"False\""),
                    "视口 XAML：纯白不透明轮廓 Path 不挡鼠标，三维视口背景透明，白底垫在模型下面");

                string modelSceneSource = System.IO.File.ReadAllText(modelScenePath);
                checks.That(modelSceneSource.Contains("public Geometry BuildOutline(PerspectiveCamera camera, double width, double height)")
                    && modelSceneSource.Contains("OutlineChanged?.Invoke")
                    && !modelSceneSource.Contains("AddGlowShells") && !modelSceneSource.Contains("glowShells"),
                    "场景：轮廓改由投影计算提供，三维倒壳已彻底移除");

                string viewModelSource = System.IO.File.ReadAllText(viewModelPath);
                checks.That(viewModelSource.Contains("StandAppearance appearance = StandAppearance.From(flags);")
                    && viewModelSource.Contains("PreviewScene.SetAppearance(appearance);"),
                    "视图模型：ShowArms / NoBasePlate / Invisible / Small / Glowing 五个开关打包成 StandAppearance 一次下发给场景");
                checks.That(viewModelSource.Contains("new ModelScene(meshes, binding, standMaterial, model)"),
                    "视图模型：建场景时把模型源传进去备投影轮廓");
                checks.That(viewModelSource.Contains("\"Invisible\" => \"隐身：隐藏盔甲架，身上的装备照常渲染\"")
                    && viewModelSource.Contains("\"ShowArms\" => \"显示双臂（默认隐藏双臂，勾选后显示）\"")
                    && viewModelSource.Contains("\"Small\" => \"小号盔甲架：架体和装备一起缩成小僵尸的尺寸（成人一半）\"")
                    && viewModelSource.Contains("\"Glowing\" => \"发光：盔甲架描边发白光\""),
                    "NBT 页的悬停提示说清五个开关的效果");
                int refreshCalls = CountOf(viewModelSource, "RefreshPreviewFlags();");
                checks.That(refreshCalls == 3, "RefreshPreviewFlags 的调用点齐全：勾选、撤销/重做、载入各一处",
                    "出现次数=" + refreshCalls);
            }

            #endregion
        }

        private static int CountOf(string text, string token)
        {
            int count = 0;
            for (int index = text.IndexOf(token, StringComparison.Ordinal); index >= 0;
                index = text.IndexOf(token, index + token.Length, StringComparison.Ordinal))
            {
                count++;
            }
            return count;
        }

        private static GeometryModel3D FindArmorModel(PartVisual host, Material material)
        {
            foreach (ModelVisual3D child in host.Visual.Children)
            {
                if (child.Content is GeometryModel3D model && ReferenceEquals(model.Material, material))
                {
                    return model;
                }
            }
            return null;
        }

        private static Visual3D FindArmorVisual(PartVisual host, GeometryModel3D model)
        {
            foreach (ModelVisual3D child in host.Visual.Children)
            {
                if (ReferenceEquals(child.Content, model))
                {
                    return child;
                }
            }
            return null;
        }

        private static bool LayoutChangedBounds(Rect3D small, Rect3D full)
        {
            const double tolerance = 1e-9;
            return CloseTo(small.X, full.X * 0.5, tolerance)
                && CloseTo(small.Y, full.Y * 0.5, tolerance)
                && CloseTo(small.Z, full.Z * 0.5, tolerance)
                && CloseTo(small.SizeX, full.SizeX * 0.5, tolerance)
                && CloseTo(small.SizeY, full.SizeY * 0.5, tolerance)
                && CloseTo(small.SizeZ, full.SizeZ * 0.5, tolerance);
        }
    }
}
