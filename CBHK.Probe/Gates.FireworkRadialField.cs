using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;
using CBHK.Utility.Visual.FireworkRocket.Contour;
using CBHK.Utility.Visual.FireworkRocket.Models;
using CBHK.Utility.Visual.FireworkRocket.Simulation;
using CBHK.Utility.Visual.FireworkRocket.VelocityField;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 星形烟花径向初速度场：轮廓采样、径向速度场、扰动/立体朝向与阻尼重力积分。
        /// </summary>
        public static int FireworkRadialFieldGate()
        {
            Checks checks = new();

            // ── 1. 轮廓采样 ──────────────────────────────────────────────
            StarContourSettings contour = new()
            {
                StarPoints = 5,
                OuterRadius = 2.0,
                InnerRadiusRatio = 0.4,
            };
            IStarContourSampler sampler = new LinearStarContourSampler();
            IReadOnlyList<Vector3D> samples = sampler.Sample(contour, 100);
            double innerRadius = contour.OuterRadius * contour.InnerRadiusRatio;
            List<Vector3D> vertices = FireworkBuildStarVertices(contour);
            double perimeter = FireworkPolygonPerimeter(vertices);
            double[] arcs = new double[samples.Count];
            bool planar = true;
            bool inBand = true;
            bool onEdge = true;
            double minRadius = double.MaxValue;
            double maxRadius = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                Vector3D sample = samples[i];
                planar &= Math.Abs(sample.Z) < 1e-12;
                double radius = sample.Length;
                minRadius = Math.Min(minRadius, radius);
                maxRadius = Math.Max(maxRadius, radius);
                inBand &= radius >= innerRadius - 1e-9 && radius <= contour.OuterRadius + 1e-9;
                onEdge &= FireworkDistanceToPolygon(sample, vertices, out arcs[i]) < 1e-9;
            }
            bool uniformArc = true;
            double expectedStep = perimeter / samples.Count;
            for (int i = 0; i < samples.Count; i++)
            {
                double next = i + 1 < samples.Count ? arcs[i + 1] : arcs[0] + perimeter;
                uniformArc &= Math.Abs(next - arcs[i] - expectedStep) < 1e-9;
            }
            checks.That(samples.Count == 100, "轮廓采样数量与 sampleCount 一致", "count=" + samples.Count);
            checks.That(planar, "轮廓采样点全部位于 XY 平面");
            checks.That(onEdge && inBand, "采样点落在星形边上且半径位于内外半径区间", $"radius=[{minRadius:F6},{maxRadius:F6}]");
            checks.That(Math.Abs(maxRadius - contour.OuterRadius) < 1e-9 && Math.Abs(minRadius - innerRadius) < 1e-9,
                "轮廓包含外顶点与内凹顶点极值半径", $"outer={maxRadius:F6} inner={minRadius:F6}");
            checks.That(uniformArc, "相邻采样点（含首尾）按弧长等距", "step=" + expectedStep.ToString("F9"));

            // 独立几何判定：不外借测试侧的顶点生成公式，直接以采样结果的极角和半径交叉核对星形结构。
            IReadOnlyList<Vector3D> verticesSampled = sampler.Sample(contour, contour.StarPoints * 2);
            bool vertexShape = verticesSampled.Count == contour.StarPoints * 2;
            double angleStep = Math.PI / contour.StarPoints;
            double previousAngle = 0;
            for (int i = 0; i < verticesSampled.Count && vertexShape; i++)
            {
                Vector3D point = verticesSampled[i];
                double radius = Math.Sqrt(point.X * point.X + point.Y * point.Y);
                double expectedRadius = i % 2 == 0 ? contour.OuterRadius : innerRadius;
                double angle = Math.Atan2(point.Y, point.X);
                if (angle < 0)
                {
                    angle += 2 * Math.PI;
                }
                vertexShape &= Math.Abs(point.Z) < 1e-12
                    && Math.Abs(radius - expectedRadius) < 1e-9
                    && Math.Abs(point.Length - radius) < 1e-9;
                if (i > 0)
                {
                    double delta = angle - previousAngle;
                    if (delta <= 0)
                    {
                        delta += 2 * Math.PI;
                    }
                    vertexShape &= Math.Abs(delta - angleStep) < 1e-9;
                }
                else
                {
                    // 起始外顶点朝下（-Y），不依赖采样器的顶点列表。
                    vertexShape &= Math.Abs(point.X) < 1e-9 && Math.Abs(point.Y + contour.OuterRadius) < 1e-9;
                }
                previousAngle = angle;
            }
            if (vertexShape)
            {
                Vector3D first = verticesSampled[0];
                Vector3D last = verticesSampled[verticesSampled.Count - 1];
                double closingDelta = Math.Atan2(first.Y, first.X) - Math.Atan2(last.Y, last.X);
                if (closingDelta <= 0)
                {
                    closingDelta += 2 * Math.PI;
                }
                vertexShape &= Math.Abs(closingDelta - angleStep) < 1e-9;
            }
            checks.That(vertexShape, "星形顶点采样（2×StarPoints）独立验证：外/内半径交替、极角等步进且闭合", "step=" + angleStep.ToString("F9"));

            StarContourSettings triangle = contour with { StarPoints = 3 };
            IReadOnlyList<Vector3D> triangleSamples = sampler.Sample(triangle, 6);
            bool triangleShape = triangleSamples.Count == 6;
            for (int i = 0; i < triangleSamples.Count && triangleShape; i++)
            {
                double radius = Math.Sqrt(triangleSamples[i].X * triangleSamples[i].X + triangleSamples[i].Y * triangleSamples[i].Y);
                double expectedRadius = i % 2 == 0 ? triangle.OuterRadius : triangle.OuterRadius * triangle.InnerRadiusRatio;
                triangleShape &= Math.Abs(radius - expectedRadius) < 1e-9;
            }
            checks.That(triangleShape, "StarPoints=3 时 6 顶点采样内外半径仍交替正确");

            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => sampler.Sample(contour with { StarPoints = 2 }, 10)), "StarPoints<3 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => sampler.Sample(contour with { OuterRadius = 0 }, 10)), "OuterRadius<=0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => sampler.Sample(contour with { InnerRadiusRatio = 0 }, 10)), "InnerRadiusRatio<=0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => sampler.Sample(contour with { InnerRadiusRatio = 1 }, 10)), "InnerRadiusRatio>=1 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => sampler.Sample(contour, 0)), "sampleCount<=0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => sampler.Sample(contour with { OuterRadius = double.NaN }, 10)), "OuterRadius=NaN 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => sampler.Sample(contour with { OuterRadius = double.PositiveInfinity }, 10)), "OuterRadius=Infinity 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => sampler.Sample(contour with { InnerRadiusRatio = double.NaN }, 10)), "InnerRadiusRatio=NaN 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => sampler.Sample(contour with { InnerRadiusRatio = double.PositiveInfinity }, 10)), "InnerRadiusRatio=Infinity 抛 ArgumentOutOfRangeException");

            // ── 2. 星形初速度场（关闭全部随机项） ─────────────────────────
            StarExplosionSettings strictSettings = new()
            {
                Contour = contour,
                Velocity = new VelocityFieldSettings
                {
                    ParticleCount = 200,
                    BaseSpeed = 8.0,
                    SpeedVariation = 0,
                    VelocityJitter = 0,
                    NormalThickness = 0,
                    CenterJitter = 0,
                    RandomizeOrientation = false,
                },
            };
            IRadialVelocityFieldGenerator<StarExplosionSettings> generator = new StarRadialVelocityFieldGenerator(sampler);
            IReadOnlyList<ParticleState> strictField = generator.Generate(strictSettings, seed: 7);
            IReadOnlyList<Vector3D> strictSamples = sampler.Sample(contour, strictSettings.Velocity.ParticleCount);
            bool atOrigin = true;
            bool matchesSample = true;
            bool zeroZ = true;
            double speedScale = strictSettings.Velocity.BaseSpeed / contour.OuterRadius;
            double minSpeed = double.MaxValue;
            double maxSpeed = 0;
            for (int i = 0; i < strictField.Count; i++)
            {
                ParticleState particle = strictField[i];
                atOrigin &= particle.Position.Length == 0 && particle.Age == 0;
                Vector3D expected = strictSamples[i] * speedScale;
                matchesSample &= (particle.Velocity - expected).Length < 1e-9;
                zeroZ &= Math.Abs(particle.Velocity.Z) < 1e-12;
                double speed = particle.Velocity.Length;
                minSpeed = Math.Min(minSpeed, speed);
                maxSpeed = Math.Max(maxSpeed, speed);
            }
            checks.That(strictField.Count == 200, "初速度场粒子数与 ParticleCount 一致", "count=" + strictField.Count);
            checks.That(atOrigin, "CenterJitter=0 时初始位置全部位于爆炸中心且 Age=0");
            checks.That(matchesSample && zeroZ, "关闭随机项后速度严格等于 轮廓采样点×(BaseSpeed/OuterRadius) 且位于 XY 平面");
            checks.That(Math.Abs(maxSpeed - strictSettings.Velocity.BaseSpeed) < 1e-9 && Math.Abs(minSpeed - strictSettings.Velocity.BaseSpeed * contour.InnerRadiusRatio) < 1e-9,
                "外顶点/内凹基础速度分别为 BaseSpeed 与 BaseSpeed×InnerRadiusRatio", $"speed=[{minSpeed:F6},{maxSpeed:F6}]");

            IReadOnlyList<ParticleState> strictRepeat = generator.Generate(strictSettings, seed: 7);
            bool repeatable = strictRepeat.Count == strictField.Count;
            for (int i = 0; repeatable && i < strictField.Count; i++)
            {
                repeatable &= strictField[i].Position == strictRepeat[i].Position
                    && strictField[i].Velocity == strictRepeat[i].Velocity
                    && strictField[i].Age == strictRepeat[i].Age;
            }
            checks.That(repeatable, "同一配置与同一 seed 生成完全相同的粒子场");

            // ── 3. 速度倍率、扰动、中心抖动与立体朝向 ───────────────────
            StarExplosionSettings variedSettings = strictSettings with
            {
                Velocity = strictSettings.Velocity with { SpeedVariation = 0.2 },
            };
            IReadOnlyList<ParticleState> variedField = generator.Generate(variedSettings, seed: 11);
            bool speedInBand = true;
            bool speedDiffers = false;
            double firstScale = -1;
            for (int i = 0; i < variedField.Count; i++)
            {
                double baseSpeed = (strictSamples[i] * speedScale).Length;
                double ratio = variedField[i].Velocity.Length / baseSpeed;
                speedInBand &= ratio >= 1 - 0.2 - 1e-9 && ratio <= 1 + 0.2 + 1e-9;
                if (firstScale < 0)
                {
                    firstScale = ratio;
                }
                else if (Math.Abs(ratio - firstScale) > 1e-9)
                {
                    speedDiffers = true;
                }
            }
            checks.That(speedInBand && speedDiffers, "SpeedVariation 使速度倍率落在 ±SpeedVariation 内且各不相同");

            StarExplosionSettings perturbedSettings = strictSettings with
            {
                Velocity = new VelocityFieldSettings
                {
                    ParticleCount = 300,
                    BaseSpeed = 8.0,
                    SpeedVariation = 0.12,
                    VelocityJitter = 0.1,
                    NormalThickness = 0.3,
                    CenterJitter = 0.05,
                    RandomizeOrientation = false,
                },
            };
            IReadOnlyList<ParticleState> perturbedField = generator.Generate(perturbedSettings, seed: 99);
            bool centerInBall = true;
            bool centerMoved = false;
            bool hasNormalThickness = false;
            for (int i = 0; i < perturbedField.Count; i++)
            {
                ParticleState particle = perturbedField[i];
                double posLength = particle.Position.Length;
                centerInBall &= posLength <= perturbedSettings.Velocity.CenterJitter + 1e-9;
                centerMoved |= posLength > 1e-6;
                hasNormalThickness |= Math.Abs(particle.Velocity.Z) > 1e-6;
            }
            StarExplosionSettings noJitterSettings = perturbedSettings with
            {
                Velocity = perturbedSettings.Velocity with
                {
                    SpeedVariation = 0,
                    VelocityJitter = 0,
                    NormalThickness = 0,
                },
            };
            IReadOnlyList<ParticleState> noJitterField = generator.Generate(noJitterSettings, seed: 99);
            bool hasVelocityJitter = false;
            for (int i = 0; i < perturbedField.Count; i++)
            {
                Vector3D a = perturbedField[i].Velocity;
                Vector3D b = noJitterField[i].Velocity;
                if (Vector3D.CrossProduct(a, b).Length > 1e-9)
                {
                    hasVelocityJitter = true;
                }
            }
            checks.That(centerInBall && centerMoved, "CenterJitter 初始位置位于抖动球内且不全在原点");
            checks.That(hasNormalThickness, "NormalThickness 产生局部 Z 向速度厚度");
            checks.That(hasVelocityJitter, "VelocityJitter 对速度方向产生各向同性随机扰动");

            StarExplosionSettings rotatedSettings = strictSettings with
            {
                Velocity = strictSettings.Velocity with { RandomizeOrientation = true },
            };
            IReadOnlyList<ParticleState> rotatedField = generator.Generate(rotatedSettings, seed: 7);
            bool lengthsPreserved = true;
            bool rotatedLeavesPlane = false;
            bool rigidRotation = true;
            for (int i = 0; i < rotatedField.Count; i++)
            {
                lengthsPreserved &= Math.Abs(rotatedField[i].Velocity.Length - strictField[i].Velocity.Length) < 1e-9;
                rotatedLeavesPlane |= Math.Abs(rotatedField[i].Velocity.Z) > 1e-6;
            }
            int pairCount = Math.Min(8, rotatedField.Count);
            for (int i = 0; i < pairCount; i++)
            {
                for (int j = i + 1; j < pairCount; j++)
                {
                    double before = Vector3D.DotProduct(strictField[i].Velocity, strictField[j].Velocity);
                    double after = Vector3D.DotProduct(rotatedField[i].Velocity, rotatedField[j].Velocity);
                    rigidRotation &= Math.Abs(before - after) < 1e-9;
                }
            }
            checks.That(lengthsPreserved && rigidRotation && rotatedLeavesPlane, "RandomizeOrientation 对整个星形场施加刚体旋转并离开 XY 平面");

            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = strictSettings.Velocity with { ParticleCount = 0 } }, 1)), "ParticleCount<=0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = strictSettings.Velocity with { BaseSpeed = 0 } }, 1)), "BaseSpeed<=0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = strictSettings.Velocity with { SpeedVariation = 1 } }, 1)), "SpeedVariation>=1 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = strictSettings.Velocity with { VelocityJitter = -0.1 } }, 1)), "VelocityJitter<0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = strictSettings.Velocity with { NormalThickness = -0.1 } }, 1)), "NormalThickness<0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = strictSettings.Velocity with { CenterJitter = -0.1 } }, 1)), "CenterJitter<0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = strictSettings.Velocity with { BaseSpeed = double.NaN } }, 1)), "BaseSpeed=NaN 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = strictSettings.Velocity with { BaseSpeed = double.PositiveInfinity } }, 1)), "BaseSpeed=Infinity 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = strictSettings.Velocity with { SpeedVariation = double.NaN } }, 1)), "SpeedVariation=NaN 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = strictSettings.Velocity with { VelocityJitter = double.NaN } }, 1)), "VelocityJitter=NaN 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = strictSettings.Velocity with { NormalThickness = double.PositiveInfinity } }, 1)), "NormalThickness=Infinity 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = strictSettings.Velocity with { CenterJitter = double.NaN } }, 1)), "CenterJitter=NaN 抛 ArgumentOutOfRangeException");

            // ── 4. 运动积分、寿命与阶段验证 ──────────────────────────────
            IParticleIntegrator integrator = new DragGravityIntegrator();
            ParticleMotionSettings dragOnly = new() { Drag = 1.0, Gravity = 0, GravityEnabled = false, Lifetime = 0 };
            ParticleState once = new() { Velocity = new Vector3D(2, 0, 0) };
            integrator.Step(ref once, dragOnly, 1.0);
            ParticleState four = new() { Velocity = new Vector3D(2, 0, 0) };
            for (int i = 0; i < 4; i++) integrator.Step(ref four, dragOnly, 0.25);
            checks.That(Math.Abs(once.Velocity.X - 2 * Math.Exp(-1.0)) < 1e-12, "纯阻力下速度按 exp(-Drag·dt) 衰减", $"vx={once.Velocity.X:F12}");
            checks.That(Math.Abs(once.Velocity.X - four.Velocity.X) < 1e-12,
                "指数阻尼下 1×1.0s 与 4×0.25s 的末速度一致（阻尼指数可组合）", $"vx={four.Velocity.X:F12}");
            checks.That(Math.Abs(once.Position.X - once.Velocity.X * 1.0) < 1e-12 && Math.Abs(once.Age - 1.0) < 1e-12,
                "位置使用更新后的速度（半隐式欧拉）且 Age 累加");

            ParticleMotionSettings gravity = new() { Drag = 0, Gravity = 10, GravityEnabled = true, Lifetime = 0 };
            ParticleState falling = new() { Velocity = new Vector3D(3, 0, 0) };
            integrator.Step(ref falling, gravity, 0.5);
            bool gravityApplied = Math.Abs(falling.Velocity.X - 3) < 1e-12
                && Math.Abs(falling.Velocity.Y + 5) < 1e-12
                && Math.Abs(falling.Position.X - 1.5) < 1e-12
                && Math.Abs(falling.Position.Y + 2.5) < 1e-12;
            checks.That(gravityApplied, "重力沿 -Y 叠加速度并参与同帧位移", falling.Position.ToString());
            ParticleState floating = new() { Velocity = new Vector3D(3, 0, 0) };
            integrator.Step(ref floating, gravity with { GravityEnabled = false }, 0.5);
            checks.That(floating.Velocity.Y == 0 && floating.Position.Y == 0, "GravityEnabled=false 时不施加重力");

            ParticleState untouched = floating;
            integrator.Step(ref untouched, gravity, 0);
            integrator.Step(ref untouched, gravity, -0.5);
            checks.That(untouched.Position == floating.Position && untouched.Velocity == floating.Velocity && untouched.Age == floating.Age,
                "dt<=0 时粒子状态不变");
            integrator.Step(ref untouched, gravity, double.NaN);
            integrator.Step(ref untouched, gravity, double.PositiveInfinity);
            checks.That(untouched.Position == floating.Position && untouched.Velocity == floating.Velocity && untouched.Age == floating.Age,
                "dt 为 NaN 或 Infinity 时粒子状态不变");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => { ParticleState probe = default; integrator.Step(ref probe, new ParticleMotionSettings { Drag = double.NaN }, 0.1); }), "Drag=NaN 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => { ParticleState probe = default; integrator.Step(ref probe, new ParticleMotionSettings { Gravity = double.PositiveInfinity }, 0.1); }), "Gravity=Infinity 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => { ParticleState probe = default; integrator.Step(ref probe, new ParticleMotionSettings { Drag = -1 }, 0.1); }), "Drag<0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => { ParticleState probe = default; integrator.Step(ref probe, new ParticleMotionSettings { Gravity = -1 }, 0.1); }), "Gravity<0 抛 ArgumentOutOfRangeException");

            StarExplosionSimulation simulation = StarExplosionSimulation.CreateDefault(new StarExplosionSettings(), seed: 42);
            ParticleState initialZero = simulation.Particles[0];
            checks.That(simulation.Particles.Count == 256 && simulation.AliveCount == 256, "默认粒子场粒子数 256 且初始全部存活");
            simulation.Update(0.1);
            checks.That(simulation.Particles[0].Age > 0, "Update 推进存活粒子 Age");
            ParticleState movedZero = simulation.Particles[0];
            simulation.Update(0);
            simulation.Update(-1);
            checks.That(simulation.Particles[0].Position == movedZero.Position && simulation.Particles[0].Velocity == movedZero.Velocity && simulation.Particles[0].Age == movedZero.Age,
                "仿真 Update(dt<=0) 不改变状态");
            simulation.Update(double.NaN);
            simulation.Update(double.PositiveInfinity);
            checks.That(simulation.Particles[0].Position == movedZero.Position && simulation.Particles[0].Velocity == movedZero.Velocity && simulation.Particles[0].Age == movedZero.Age,
                "仿真 Update(dt=NaN/Infinity) 不改变状态");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => StarExplosionSimulation.CreateDefault(new StarExplosionSettings { Motion = new ParticleMotionSettings { Lifetime = double.NaN } }, 1)), "Lifetime=NaN 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => StarExplosionSimulation.CreateDefault(new StarExplosionSettings { Motion = new ParticleMotionSettings { Lifetime = double.PositiveInfinity } }, 1)), "Lifetime=Infinity 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => StarExplosionSimulation.CreateDefault(new StarExplosionSettings { Motion = new ParticleMotionSettings { Drag = double.NaN } }, 1)), "仿真 Drag=NaN 抛 ArgumentOutOfRangeException");
            simulation.Reset();
            checks.That(simulation.Particles[0].Position == initialZero.Position && simulation.Particles[0].Velocity == initialZero.Velocity && simulation.Particles[0].Age == 0,
                "Reset 按原 seed 恢复同一初始场");

            StarExplosionSettings shortLife = new()
            {
                Velocity = new VelocityFieldSettings { ParticleCount = 64, RandomizeOrientation = false },
                Motion = new ParticleMotionSettings { Lifetime = 0.5 },
            };
            StarExplosionSimulation lifetimeSimulation = StarExplosionSimulation.CreateDefault(shortLife, seed: 3);
            lifetimeSimulation.Update(0.25);
            checks.That(lifetimeSimulation.AliveCount == 64, "寿命未到时粒子全部存活");
            lifetimeSimulation.Update(0.25);
            checks.That(lifetimeSimulation.AliveCount == 0, "达到 Lifetime 后 AliveCount 归零");
            ParticleState dead = lifetimeSimulation.Particles[0];
            lifetimeSimulation.Update(0.5);
            checks.That(lifetimeSimulation.Particles[0].Position == dead.Position && lifetimeSimulation.Particles[0].Velocity == dead.Velocity && lifetimeSimulation.Particles[0].Age == dead.Age,
                "死亡粒子位置与速度冻结不再推进");

            // 阶段曲线：快速拉伸 → 减速 → 下坠（使用默认配置与固定 seed）
            simulation.Reset();
            int frame = 0;
            double d0 = FireworkMeanHorizontalRadius(simulation.Particles);
            double h10 = 0, y10 = 0, s10 = 0;
            double h36 = 0, y36 = 0, s36 = 0;
            double h120 = 0, y120 = 0, s120 = 0;
            for (int i = 0; i < 120; i++)
            {
                simulation.Update(1.0 / 60.0);
                frame++;
                if (frame == 6)
                {
                    h10 = FireworkMeanHorizontalRadius(simulation.Particles);
                    y10 = FireworkMeanY(simulation.Particles);
                    s10 = FireworkMeanHorizontalSpeed(simulation.Particles);
                }
                else if (frame == 36)
                {
                    h36 = FireworkMeanHorizontalRadius(simulation.Particles);
                    y36 = FireworkMeanY(simulation.Particles);
                    s36 = FireworkMeanHorizontalSpeed(simulation.Particles);
                }
                else if (frame == 120)
                {
                    h120 = FireworkMeanHorizontalRadius(simulation.Particles);
                    y120 = FireworkMeanY(simulation.Particles);
                    s120 = FireworkMeanHorizontalSpeed(simulation.Particles);
                }
            }
            double earlyRate = (h10 - d0) / 0.1;
            double lateRate = (h120 - h36) / (2.0 - 0.6);
            checks.That(earlyRate > lateRate && h120 > h36 && h36 > d0, "粒子先快速径向撑开、随后水平扩张速率衰减",
                $"early={earlyRate:F3} late={lateRate:F3} h=[{d0:F3},{h10:F3},{h36:F3},{h120:F3}]");
            checks.That(s10 > s36 && s36 > s120 && Math.Abs(s120 / s10 - Math.Exp(-1.8 * 1.9)) < 1e-9,
                "水平速度按指数阻尼衰减且不受重力影响", $"speedH=[{s10:F3},{s36:F3},{s120:F3}]");
            checks.That(y120 < y36 && y120 < -0.2, "后期粒子受重力作用向 -Y 沉降", $"y=[{y10:F3},{y36:F3},{y120:F3}]");

            Console.WriteLine($"[示例] 默认 5 角星：ParticleCount={simulation.Particles.Count}，t=0.10s 水平均半径={h10:F3} 平均水平速度={s10:F3} 平均Y={y10:F3}；");
            Console.WriteLine($"[示例] t=0.60s 水平均半径={h36:F3} 平均水平速度={s36:F3} 平均Y={y36:F3}；t=2.00s 水平均半径={h120:F3} 平均水平速度={s120:F3} 平均Y={y120:F3}，存活={simulation.AliveCount}");

            return checks.Finish("firework-radial-field");
        }

        private static bool FireworkThrows<T>(Action action) where T : Exception
        {
            try
            {
                action();
                return false;
            }
            catch (T)
            {
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static List<Vector3D> FireworkBuildStarVertices(StarContourSettings settings)
        {
            List<Vector3D> vertices = new(settings.StarPoints * 2);
            double innerRadius = settings.OuterRadius * settings.InnerRadiusRatio;
            double step = 2 * Math.PI / settings.StarPoints;
            for (int k = 0; k < settings.StarPoints; k++)
            {
                double outerAngle = -Math.PI / 2 + k * step;
                double innerAngle = outerAngle + step / 2;
                vertices.Add(new Vector3D(Math.Cos(outerAngle) * settings.OuterRadius, Math.Sin(outerAngle) * settings.OuterRadius, 0));
                vertices.Add(new Vector3D(Math.Cos(innerAngle) * innerRadius, Math.Sin(innerAngle) * innerRadius, 0));
            }
            return vertices;
        }

        private static double FireworkPolygonPerimeter(List<Vector3D> vertices)
        {
            double perimeter = 0;
            for (int i = 0; i < vertices.Count; i++)
            {
                perimeter += (vertices[(i + 1) % vertices.Count] - vertices[i]).Length;
            }
            return perimeter;
        }

        private static double FireworkDistanceToPolygon(Vector3D point, List<Vector3D> vertices, out double arcLength)
        {
            double best = double.MaxValue;
            double bestArc = 0;
            double traversed = 0;
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3D start = vertices[i];
                Vector3D end = vertices[(i + 1) % vertices.Count];
                Vector3D edge = end - start;
                double lengthSquared = edge.LengthSquared;
                double length = Math.Sqrt(lengthSquared);
                double t = lengthSquared > 0 ? Vector3D.DotProduct(point - start, edge) / lengthSquared : 0;
                t = Math.Clamp(t, 0, 1);
                Vector3D closest = start + edge * t;
                double distance = (point - closest).Length;
                if (distance < best)
                {
                    best = distance;
                    bestArc = traversed + length * t;
                }
                traversed += length;
            }
            arcLength = bestArc;
            return best;
        }

        private static double FireworkMeanHorizontalRadius(IReadOnlyList<ParticleState> particles)
        {
            double sum = 0;
            for (int i = 0; i < particles.Count; i++)
            {
                Vector3D position = particles[i].Position;
                sum += Math.Sqrt(position.X * position.X + position.Z * position.Z);
            }
            return particles.Count == 0 ? 0 : sum / particles.Count;
        }

        private static double FireworkMeanHorizontalSpeed(IReadOnlyList<ParticleState> particles)
        {
            double sum = 0;
            for (int i = 0; i < particles.Count; i++)
            {
                Vector3D velocity = particles[i].Velocity;
                sum += Math.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
            }
            return particles.Count == 0 ? 0 : sum / particles.Count;
        }

        private static double FireworkMeanY(IReadOnlyList<ParticleState> particles)
        {
            double sum = 0;
            for (int i = 0; i < particles.Count; i++)
            {
                sum += particles[i].Position.Y;
            }
            return particles.Count == 0 ? 0 : sum / particles.Count;
        }
    }
}
