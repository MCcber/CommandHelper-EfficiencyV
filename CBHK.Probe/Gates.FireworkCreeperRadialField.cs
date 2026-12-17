using System;
using System.Collections.Generic;
using System.Linq;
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
        /// 苦力怕形烟花径向初速度场：面部轮廓预设、弧长重采样、径向速度场、扰动/刚体朝向与阻尼重力仿真。
        /// </summary>
        public static int FireworkCreeperRadialFieldGate()
        {
            Checks checks = new();

            // ── 1. 经典苦力怕脸部预设 ──────────────────────────────────────
            IReadOnlyList<CreeperFeatureContour> preset = CreeperFacePreset.CreateDefault();
            string[] names = preset.Select(feature => feature.Name).ToArray();
            checks.That(preset.Count == 4 && names.SequenceEqual(["LeftEye", "RightEye", "Nose", "Mouth"]),
                "预设包含 4 个特征：LeftEye、RightEye、Nose、Mouth");
            bool presetPlanar = true;
            bool inUnitCircle = true;
            double presetMaxRadius = 0;
            bool featuresValid = true;
            foreach (CreeperFeatureContour feature in preset)
            {
                featuresValid &= feature.Vertices.Count >= 3 && FireworkPolygonPerimeter(feature.Vertices.ToList()) > 1e-9;
                foreach (Vector3D vertex in feature.Vertices)
                {
                    presetPlanar &= Math.Abs(vertex.Z) < 1e-12;
                    double radius = Math.Sqrt(vertex.X * vertex.X + vertex.Y * vertex.Y);
                    presetMaxRadius = Math.Max(presetMaxRadius, radius);
                    inUnitCircle &= radius <= 1 + 1e-9;
                }
            }
            checks.That(featuresValid && presetPlanar, "每个特征至少有 3 个非退化顶点且全部位于 XY 平面");
            checks.That(inUnitCircle && Math.Abs(presetMaxRadius - 1) < 1e-9, "预设以原点为中心归一化，最远嘴角半径恰为 1",
                $"maxRadius={presetMaxRadius:F12}");

            CreeperFeatureContour leftEye = preset[0];
            CreeperFeatureContour rightEye = preset[1];
            CreeperFeatureContour nose = preset[2];
            CreeperFeatureContour mouth = preset[3];
            Vector3D leftEyeCenter = CreeperVertexCenter(leftEye.Vertices);
            Vector3D rightEyeCenter = CreeperVertexCenter(rightEye.Vertices);
            Vector3D noseCenter = CreeperVertexCenter(nose.Vertices);
            Vector3D mouthCenter = CreeperVertexCenter(mouth.Vertices);
            bool eyesMirrored = CreeperMirrorMatch(leftEye.Vertices, rightEye.Vertices);
            bool noseSymmetric = CreeperMirrorMatch(nose.Vertices, nose.Vertices);
            bool mouthSymmetric = CreeperMirrorMatch(mouth.Vertices, mouth.Vertices);
            bool layoutRecognizable = leftEyeCenter.X < 0 && rightEyeCenter.X > 0 && Math.Abs(noseCenter.X) < 1e-9
                && Math.Abs(mouthCenter.X) < 1e-9 && leftEyeCenter.Y > noseCenter.Y && noseCenter.Y > mouthCenter.Y;
            checks.That(eyesMirrored && noseSymmetric && mouthSymmetric, "左右眼对称，鼻子与嘴巴关于中轴镜像对称");
            checks.That(layoutRecognizable, "眼睛在鼻子上方、鼻子在嘴巴上方且五官关于中心横向对称",
                $"eyeY={leftEyeCenter.Y:F3} noseY={noseCenter.Y:F3} mouthY={mouthCenter.Y:F3}");

            // ── 2. 弧长重采样 ──────────────────────────────────────────────
            ICreeperContourSampler sampler = new LinearCreeperContourSampler();
            CreeperContourSettings contour = new();
            const int sampleCount = 200;
            IReadOnlyList<Vector3D> samples = sampler.Sample(contour, sampleCount);
            checks.That(samples.Count == sampleCount, "采样数量与 sampleCount 一致");
            List<Vector3D>[] featurePolygons = preset.Select(feature => feature.Vertices.Select(vertex => vertex * contour.Scale).ToList()).ToArray();
            bool samplesPlanar = true;
            bool samplesOnEdges = true;
            bool samplesInUnitCircle = true;
            int[] featureHits = new int[featurePolygons.Length];
            foreach (Vector3D sample in samples)
            {
                samplesPlanar &= Math.Abs(sample.Z) < 1e-12;
                samplesInUnitCircle &= sample.Length <= contour.Scale + 1e-9;
                double bestDistance = double.MaxValue;
                int bestFeature = -1;
                for (int i = 0; i < featurePolygons.Length; i++)
                {
                    double distance = FireworkDistanceToPolygon(sample, featurePolygons[i], out _);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        bestFeature = i;
                    }
                }
                samplesOnEdges &= bestDistance < 1e-9;
                if (bestFeature >= 0 && bestDistance < 1e-9)
                {
                    featureHits[bestFeature]++;
                }
            }
            checks.That(samplesPlanar && samplesOnEdges && samplesInUnitCircle, "所有采样点位于 XY 平面并严格落在缩放后的特征多边形边上");
            checks.That(featureHits.All(hit => hit > 0), "四个面部特征均获得采样点，不存在被稀疏遗漏的特征",
                $"hits=[{string.Join(",", featureHits)}]");
            IReadOnlyList<Vector3D> repeatedSamples = sampler.Sample(contour, sampleCount);
            checks.That(samples.Zip(repeatedSamples, (a, b) => (a - b).Length < 1e-12).All(ok => ok), "相同配置重复采样结果逐点一致");

            CreeperContourSettings scaledContour = contour with { Scale = 2.0 };
            IReadOnlyList<Vector3D> scaledSamples = sampler.Sample(scaledContour, sampleCount);
            bool scaledCorrectly = true;
            for (int i = 0; i < samples.Count; i++)
            {
                Vector3D expected = samples[i] * 2.0;
                scaledCorrectly &= (scaledSamples[i] - expected).Length < 1e-9;
            }
            checks.That(scaledCorrectly, "Scale 按比例缩放所有特征采样点");

            CreeperContourSettings squareContour = contour with
            {
                Scale = 1.0,
                Features =
                [
                    new CreeperFeatureContour("Square",
                    [
                        new Vector3D(0, 0, 0), new Vector3D(2, 0, 0),
                        new Vector3D(2, 2, 0), new Vector3D(0, 2, 0),
                    ]),
                ],
            };
            IReadOnlyList<Vector3D> squareSamples = sampler.Sample(squareContour, 8);
            Vector3D[] expectedSquare =
            [
                new(0, 0, 0), new(1, 0, 0), new(2, 0, 0), new(2, 1, 0),
                new(2, 2, 0), new(1, 2, 0), new(0, 2, 0), new(0, 1, 0),
            ];
            bool squareUniform = squareSamples.Count == 8;
            for (int i = 0; i < expectedSquare.Length && i < squareSamples.Count; i++)
            {
                squareUniform &= (squareSamples[i] - expectedSquare[i]).Length < 1e-12;
            }
            checks.That(squareUniform, "单特征方形轮廓 8 点采样沿弧长均匀并命中四角");

            checks.That(FireworkThrows<ArgumentNullException>(() => sampler.Sample(null, 8)), "采样配置为 null 抛 ArgumentNullException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => sampler.Sample(contour, 0)), "sampleCount<=0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => sampler.Sample(contour, 3)), "sampleCount 小于特征数量时抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentException>(() => sampler.Sample(contour with { Features = [] }, 8)), "Features 为空抛 ArgumentException");
            checks.That(FireworkThrows<ArgumentNullException>(() => sampler.Sample(contour with { Features = null }, 8)), "Features 为 null 抛 ArgumentNullException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => sampler.Sample(contour with { Scale = 0 }, 8)), "Scale<=0 抛 ArgumentOutOfRangeException");
            CreeperContourSettings twoVertices = contour with
            {
                Features = [new CreeperFeatureContour("Line", [new Vector3D(0, 0, 0), new Vector3D(1, 0, 0)])],
            };
            checks.That(FireworkThrows<ArgumentException>(() => sampler.Sample(twoVertices, 8)), "特征顶点少于 3 个抛 ArgumentException");
            CreeperContourSettings nonPlanar = contour with
            {
                Features = [new CreeperFeatureContour("Tilted", [new Vector3D(0, 0, 0), new Vector3D(1, 0, 0), new Vector3D(0, 1, 0.1)])],
            };
            checks.That(FireworkThrows<ArgumentException>(() => sampler.Sample(nonPlanar, 8)), "非 XY 平面顶点抛 ArgumentException");
            CreeperContourSettings degenerate = contour with
            {
                Features = [new CreeperFeatureContour("Point", [new Vector3D(0, 0, 0), new Vector3D(0, 0, 0), new Vector3D(0, 0, 0)])],
            };
            checks.That(FireworkThrows<ArgumentException>(() => sampler.Sample(degenerate, 8)), "零周长特征轮廓抛 ArgumentException");

            // ── 3. 径向初速度场：严格模式保形 ─────────────────────────────
            IRadialVelocityFieldGenerator<CreeperExplosionSettings> generator = new CreeperRadialVelocityFieldGenerator(sampler);
            CreeperExplosionSettings strictSettings = new()
            {
                Contour = contour,
                Velocity = new VelocityFieldSettings
                {
                    ParticleCount = sampleCount,
                    BaseSpeed = 8.0,
                    SpeedVariation = 0,
                    VelocityJitter = 0,
                    NormalThickness = 0,
                    CenterJitter = 0,
                    RandomizeOrientation = false,
                },
            };
            IReadOnlyList<ParticleState> strictField = generator.Generate(strictSettings, seed: 123);
            bool allAtCenter = true;
            bool allAgeZero = true;
            bool velocityMatchesSample = true;
            bool strictVelocityPlanar = true;
            double maxStrictSpeed = 0;
            double strictScale = strictSettings.Velocity.BaseSpeed / strictSettings.Contour.Scale;
            for (int i = 0; i < strictField.Count; i++)
            {
                ParticleState particle = strictField[i];
                allAtCenter &= particle.Position.Length < 1e-12;
                allAgeZero &= particle.Age == 0;
                Vector3D expectedVelocity = samples[i] * strictScale;
                velocityMatchesSample &= (particle.Velocity - expectedVelocity).Length < 1e-9;
                strictVelocityPlanar &= Math.Abs(particle.Velocity.Z) < 1e-12;
                maxStrictSpeed = Math.Max(maxStrictSpeed, particle.Velocity.Length);
            }
            checks.That(strictField.Count == sampleCount && allAtCenter && allAgeZero, "严格模式粒子数量正确、初始位置均在爆炸中心且 Age=0");
            checks.That(velocityMatchesSample && strictVelocityPlanar, "关闭随机项时初速度严格等于轮廓采样点 ×(BaseSpeed/Scale) 且保留在 XY 平面");
            checks.That(maxStrictSpeed <= strictSettings.Velocity.BaseSpeed + 1e-9 && maxStrictSpeed > strictSettings.Velocity.BaseSpeed * 0.98,
                "BaseSpeed 对应归一化外沿速度，最远嘴角附近粒子速度接近且不超过 BaseSpeed", $"maxSpeed={maxStrictSpeed:F6}");
            IReadOnlyList<ParticleState> strictRepeat = generator.Generate(strictSettings, seed: 123);
            checks.That(strictField.Zip(strictRepeat, (a, b) => a.Velocity == b.Velocity && a.Position == b.Position).All(ok => ok), "严格模式同 seed 输出完全一致");

            CreeperExplosionSettings defaultSettings = new();
            IReadOnlyList<ParticleState> defaultA = generator.Generate(defaultSettings, seed: 42);
            IReadOnlyList<ParticleState> defaultB = generator.Generate(defaultSettings, seed: 42);
            IReadOnlyList<ParticleState> defaultC = generator.Generate(defaultSettings, seed: 43);
            checks.That(defaultA.Zip(defaultB, (a, b) => a.Position == b.Position && a.Velocity == b.Velocity).All(ok => ok)
                && defaultA.Zip(defaultC, (a, b) => a.Velocity != b.Velocity).Any(ok => ok), "默认随机配置同 seed 可复现，不同 seed 产生不同速度场");

            // ── 4. 倍率、方向扰动、法向厚度、中心抖动与整体旋转 ───────────
            VelocityFieldSettings baseVelocity = new()
            {
                ParticleCount = sampleCount,
                BaseSpeed = 8.0,
                SpeedVariation = 0,
                VelocityJitter = 0,
                NormalThickness = 0,
                CenterJitter = 0,
                RandomizeOrientation = false,
            };
            IReadOnlyList<ParticleState> speedVaried = generator.Generate(strictSettings with
                { Velocity = baseVelocity with { SpeedVariation = 0.2 } }, seed: 7);
            double minRatio = double.MaxValue, maxRatio = 0;
            bool speedPlanar = true;
            for (int i = 0; i < speedVaried.Count; i++)
            {
                Vector3D baseVector = samples[i] * strictScale;
                Vector3D velocity = speedVaried[i].Velocity;
                double ratio = Vector3D.DotProduct(velocity, baseVector) / baseVector.LengthSquared;
                minRatio = Math.Min(minRatio, ratio);
                maxRatio = Math.Max(maxRatio, ratio);
                speedPlanar &= Math.Abs(velocity.Z) < 1e-12;
            }
            checks.That(speedPlanar && minRatio >= 0.8 - 1e-9 && maxRatio <= 1.2 + 1e-9 && maxRatio - minRatio > 0.2,
                "SpeedVariation 仅沿径向产生 ±SpeedVariation 的速度倍率变化", $"ratio=[{minRatio:F3},{maxRatio:F3}]");

            IReadOnlyList<ParticleState> jittered = generator.Generate(strictSettings with
                { Velocity = baseVelocity with { VelocityJitter = 0.1 } }, seed: 7);
            double maxJitter = 0, maxPerpJitter = 0, maxJitterZ = 0;
            for (int i = 0; i < jittered.Count; i++)
            {
                Vector3D baseVector = samples[i] * strictScale;
                Vector3D delta = jittered[i].Velocity - baseVector;
                double perpendicular = (delta - baseVector * (Vector3D.DotProduct(delta, baseVector) / baseVector.LengthSquared)).Length;
                maxJitter = Math.Max(maxJitter, delta.Length);
                maxPerpJitter = Math.Max(maxPerpJitter, perpendicular);
                maxJitterZ = Math.Max(maxJitterZ, Math.Abs(delta.Z));
            }
            checks.That(maxJitter <= 8.0 * 0.1 + 1e-9 && maxJitter > 0 && maxPerpJitter > 1e-3 && maxJitterZ > 1e-3,
                "VelocityJitter 产生长度受限的各向同性方向扰动", $"maxJitter={maxJitter:F4} perp={maxPerpJitter:F4} z={maxJitterZ:F4}");

            IReadOnlyList<ParticleState> thick = generator.Generate(strictSettings with
                { Velocity = baseVelocity with { NormalThickness = 0.2 } }, seed: 7);
            bool thicknessBasePreserved = true;
            double maxThicknessZ = 0;
            bool hasBothSigns = false;
            bool positiveZ = false, negativeZ = false;
            for (int i = 0; i < thick.Count; i++)
            {
                Vector3D baseVector = samples[i] * strictScale;
                Vector3D velocity = thick[i].Velocity;
                thicknessBasePreserved &= Math.Abs(velocity.X - baseVector.X) < 1e-12 && Math.Abs(velocity.Y - baseVector.Y) < 1e-12;
                maxThicknessZ = Math.Max(maxThicknessZ, Math.Abs(velocity.Z));
                positiveZ |= velocity.Z > 1e-6;
                negativeZ |= velocity.Z < -1e-6;
            }
            hasBothSigns = positiveZ && negativeZ;
            checks.That(thicknessBasePreserved && maxThicknessZ <= 8.0 * 0.2 + 1e-9 && maxThicknessZ > 0.8 && hasBothSigns,
                "NormalThickness 仅沿局部 Z 法向加入受限厚度扰动", $"maxZ={maxThicknessZ:F4}");

            IReadOnlyList<ParticleState> centered = generator.Generate(strictSettings with
                { Velocity = baseVelocity with { CenterJitter = 0.05 } }, seed: 7);
            bool inJitterBall = true, centerMoved = false, centerVelocityEqual = true;
            for (int i = 0; i < centered.Count; i++)
            {
                inJitterBall &= centered[i].Position.Length <= 0.05 + 1e-9;
                centerMoved |= centered[i].Position.Length > 0.01;
                centerVelocityEqual &= (centered[i].Velocity - strictField[i].Velocity).Length < 1e-12;
            }
            checks.That(inJitterBall && centerMoved && centerVelocityEqual, "CenterJitter 将初始位置限制在抖动球内且不影响初速度");

            IReadOnlyList<ParticleState> rotated = generator.Generate(strictSettings with
                { Velocity = baseVelocity with { RandomizeOrientation = true } }, seed: 7);
            bool lengthsPreserved = true;
            bool rotatedLeavesPlane = false;
            bool rigidRotation = true;
            for (int i = 0; i < rotated.Count; i++)
            {
                lengthsPreserved &= Math.Abs(rotated[i].Velocity.Length - strictField[i].Velocity.Length) < 1e-9;
                rotatedLeavesPlane |= Math.Abs(rotated[i].Velocity.Z) > 1e-6;
            }
            for (int i = 0; i < 8; i++)
            {
                for (int j = i + 1; j < 8; j++)
                {
                    double before = Vector3D.DotProduct(strictField[i].Velocity, strictField[j].Velocity);
                    double after = Vector3D.DotProduct(rotated[i].Velocity, rotated[j].Velocity);
                    rigidRotation &= Math.Abs(before - after) < 1e-9;
                }
            }
            checks.That(lengthsPreserved && rigidRotation && rotatedLeavesPlane, "RandomizeOrientation 对整个苦力怕速度场施加同一刚体旋转并离开 XY 平面");

            checks.That(FireworkThrows<ArgumentNullException>(() => generator.Generate(null, 1)), "配置为 null 抛 ArgumentNullException");
            checks.That(FireworkThrows<ArgumentNullException>(() => generator.Generate(strictSettings with { Contour = null }, 1)), "Contour 为 null 抛 ArgumentNullException");
            checks.That(FireworkThrows<ArgumentNullException>(() => generator.Generate(strictSettings with { Velocity = null }, 1)), "Velocity 为 null 抛 ArgumentNullException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { ParticleCount = 0 } }, 1)), "ParticleCount<=0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { BaseSpeed = 0 } }, 1)), "BaseSpeed<=0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { SpeedVariation = -0.1 } }, 1)), "SpeedVariation<0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { SpeedVariation = 1 } }, 1)), "SpeedVariation>=1 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { VelocityJitter = -0.1 } }, 1)), "VelocityJitter<0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { NormalThickness = -0.1 } }, 1)), "NormalThickness<0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { CenterJitter = -0.1 } }, 1)), "CenterJitter<0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { BaseSpeed = double.NaN } }, 1)), "BaseSpeed=NaN 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { BaseSpeed = double.PositiveInfinity } }, 1)), "BaseSpeed=Infinity 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { SpeedVariation = double.NaN } }, 1)), "SpeedVariation=NaN 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { VelocityJitter = double.NaN } }, 1)), "VelocityJitter=NaN 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { NormalThickness = double.PositiveInfinity } }, 1)), "NormalThickness=Infinity 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(strictSettings with { Velocity = baseVelocity with { CenterJitter = double.NaN } }, 1)), "CenterJitter=NaN 抛 ArgumentOutOfRangeException");

            // ── 5. 仿真、寿命与阶段曲线 ───────────────────────────────────
            CreeperExplosionSimulation simulation = CreeperExplosionSimulation.CreateDefault(new CreeperExplosionSettings(), seed: 42);
            ParticleState initialZero = simulation.Particles[0];
            checks.That(simulation.Particles.Count == 256 && simulation.AliveCount == 256, "默认苦力怕粒子场粒子数 256 且初始全部存活");
            simulation.Update(0.1);
            ParticleState movedZero = simulation.Particles[0];
            checks.That(movedZero.Age > 0, "Update 推进存活粒子 Age");
            simulation.Update(0);
            simulation.Update(-1);
            checks.That(simulation.Particles[0].Position == movedZero.Position && simulation.Particles[0].Velocity == movedZero.Velocity && simulation.Particles[0].Age == movedZero.Age,
                "仿真 Update(dt<=0) 不改变状态");
            simulation.Update(double.NaN);
            simulation.Update(double.PositiveInfinity);
            checks.That(simulation.Particles[0].Position == movedZero.Position && simulation.Particles[0].Velocity == movedZero.Velocity && simulation.Particles[0].Age == movedZero.Age,
                "仿真 Update(dt=NaN/Infinity) 不改变状态");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => CreeperExplosionSimulation.CreateDefault(new CreeperExplosionSettings { Motion = new ParticleMotionSettings { Lifetime = double.NaN } }, 1)), "Lifetime=NaN 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => CreeperExplosionSimulation.CreateDefault(new CreeperExplosionSettings { Motion = new ParticleMotionSettings { Gravity = double.PositiveInfinity } }, 1)), "仿真 Gravity=Infinity 抛 ArgumentOutOfRangeException");
            simulation.Reset();
            checks.That(simulation.Particles[0].Position == initialZero.Position && simulation.Particles[0].Velocity == initialZero.Velocity && simulation.Particles[0].Age == 0,
                "Reset 按原 seed 恢复同一初始场");

            CreeperExplosionSettings shortLife = new()
            {
                Velocity = new VelocityFieldSettings { ParticleCount = 64, RandomizeOrientation = false },
                Motion = new ParticleMotionSettings { Lifetime = 0.5 },
            };
            CreeperExplosionSimulation lifetimeSimulation = CreeperExplosionSimulation.CreateDefault(shortLife, seed: 3);
            lifetimeSimulation.Update(0.25);
            checks.That(lifetimeSimulation.AliveCount == 64, "寿命未到时粒子全部存活");
            lifetimeSimulation.Update(0.25);
            checks.That(lifetimeSimulation.AliveCount == 0, "达到 Lifetime 后 AliveCount 归零");
            ParticleState dead = lifetimeSimulation.Particles[0];
            lifetimeSimulation.Update(0.5);
            checks.That(lifetimeSimulation.Particles[0].Position == dead.Position && lifetimeSimulation.Particles[0].Velocity == dead.Velocity && lifetimeSimulation.Particles[0].Age == dead.Age,
                "死亡粒子位置与速度冻结不再推进");

            // 阶段曲线：快速径向撑开 -> 阻尼减速 -> 重力下坠（默认配置 + 固定 seed）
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
            checks.That(earlyRate > lateRate && h120 > h36 && h36 > d0, "苦力怕粒子先快速径向撑开、随后横向扩张速率衰减",
                $"early={earlyRate:F3} late={lateRate:F3} h=[{d0:F3},{h10:F3},{h36:F3},{h120:F3}]") ;
            checks.That(s10 > s36 && s36 > s120 && Math.Abs(s120 / s10 - Math.Exp(-1.8 * 1.9)) < 1e-9,
                "水平速度按指数阻尼衰减且不受重力影响", $"speedH=[{s10:F3},{s36:F3},{s120:F3}]");
            checks.That(y120 < y36 && y36 < y10 && y120 < -0.2, "后期粒子受重力作用向 -Y 沉降",
                $"y=[{y10:F3},{y36:F3},{y120:F3}]");

            Console.WriteLine($"[示例] 苦力怕脸：ParticleCount={simulation.Particles.Count}，t=0.10s 水平均半径={h10:F3} 平均水平速度={s10:F3} 平均Y={y10:F3}；");
            Console.WriteLine($"[示例] t=0.60s 水平均半径={h36:F3} 平均水平速度={s36:F3} 平均Y={y36:F3}；t=2.00s 水平均半径={h120:F3} 平均水平速度={s120:F3} 平均Y={y120:F3}，存活={simulation.AliveCount}");

            return checks.Finish("firework-creeper-radial-field");
        }

        private static Vector3D CreeperVertexCenter(IReadOnlyList<Vector3D> vertices)
        {
            Vector3D sum = default;
            for (int i = 0; i < vertices.Count; i++) sum += vertices[i];
            return sum * (1.0 / vertices.Count);
        }

        private static bool CreeperMirrorMatch(IReadOnlyList<Vector3D> source, IReadOnlyList<Vector3D> mirrored)
        {
            foreach (Vector3D point in source)
            {
                bool found = false;
                foreach (Vector3D candidate in mirrored)
                {
                    if (Math.Abs(candidate.X + point.X) < 1e-9 && Math.Abs(candidate.Y - point.Y) < 1e-9 && Math.Abs(candidate.Z) < 1e-12)
                    {
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
