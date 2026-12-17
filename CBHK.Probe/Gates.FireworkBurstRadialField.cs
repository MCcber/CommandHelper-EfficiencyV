using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;
using CBHK.Utility.Visual.FireworkRocket.Models;
using CBHK.Utility.Visual.FireworkRocket.Simulation;
using CBHK.Utility.Visual.FireworkRocket.VelocityField;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 爆裂/喷射形烟花径向初速度场：均匀球面/圆锥采样、偏置混合、速度波动、中心抖动与阻尼重力仿真。
        /// </summary>
        public static int FireworkBurstRadialFieldGate()
        {
            Checks checks = new();
            IRadialVelocityFieldGenerator<BurstExplosionSettings> generator = new BurstRadialVelocityFieldGenerator();

            // ── 1. 全向均匀球面（JetBias=0） ────────────────────────────────
            BurstExplosionSettings isotropic = new()
            {
                Velocity = new BurstVelocityFieldSettings
                {
                    ParticleCount = 4096,
                    BaseSpeed = 8.0,
                    SpeedVariation = 0,
                    CenterJitter = 0,
                    JetBias = 0,
                    JetConeHalfAngleDegrees = 60.0,
                    JetDirection = new Vector3D(0, 1, 0),
                },
            };
            IReadOnlyList<ParticleState> sphereField = generator.Generate(isotropic, seed: 42);
            bool allUnitSpeed = true;
            bool allOrigin = true;
            bool allAgeZero = true;
            Vector3D directionSum = default;
            int northCap = 0, southCap = 0, eastCap = 0, westCap = 0, polarBand = 0;
            double cos60 = Math.Cos(60 * Math.PI / 180);
            double cos15 = Math.Cos(15 * Math.PI / 180);
            for (int i = 0; i < sphereField.Count; i++)
            {
                ParticleState particle = sphereField[i];
                allUnitSpeed &= Math.Abs(particle.Velocity.Length - 8.0) < 1e-9;
                allOrigin &= particle.Position.Length < 1e-12;
                allAgeZero &= particle.Age == 0;
                Vector3D direction = particle.Velocity / 8.0;
                directionSum += direction;
                if (direction.Y >= cos60)
                {
                    northCap++;
                }
                if (direction.Y <= -cos60)
                {
                    southCap++;
                }
                if (direction.X >= cos60)
                {
                    eastCap++;
                }
                if (direction.X <= -cos60)
                {
                    westCap++;
                }
                if (Math.Abs(direction.Y) >= cos15)
                {
                    polarBand++;
                }
            }
            double meanDirection = directionSum.Length / sphereField.Count;
            double capFraction = (1 - cos60) / 2;
            double northFraction = northCap / (double)sphereField.Count;
            double southFraction = southCap / (double)sphereField.Count;
            double eastFraction = eastCap / (double)sphereField.Count;
            double westFraction = westCap / (double)sphereField.Count;
            double bandFraction = polarBand / (double)sphereField.Count;
            double bandExpected = 1 - cos15;
            checks.That(sphereField.Count == 4096 && allUnitSpeed && allOrigin && allAgeZero, "全向炸裂粒子数正确、初始在爆炸中心、速度大小均为 BaseSpeed 且 Age=0");
            checks.That(meanDirection < 0.06, "全向炸裂方向均值向量接近 0（无整体偏向）", $"meanLen={meanDirection:F4}");
            checks.That(
                Math.Abs(northFraction - capFraction) < 0.03 && Math.Abs(southFraction - capFraction) < 0.03
                && Math.Abs(eastFraction - capFraction) < 0.03 && Math.Abs(westFraction - capFraction) < 0.03,
                "±Y 与 ±X 四个 60° 锥内粒子占比符合球面立体角理论值 0.25",
                $"frac=[{northFraction:F3},{southFraction:F3},{eastFraction:F3},{westFraction:F3}]");
            checks.That(Math.Abs(bandFraction - bandExpected) < 0.015, "两极 15° 帽区粒子占比接近理论值（无极点聚集偏差）",
                $"band={bandFraction:F4} expected={bandExpected:F4}");

            BurstExplosionSettings otherAxis = isotropic with
            {
                Velocity = isotropic.Velocity with { JetDirection = new Vector3D(0.3, -0.4, 0.5) },
            };
            IReadOnlyList<ParticleState> otherAxisField = generator.Generate(otherAxis, seed: 42);
            checks.That(sphereField.Zip(otherAxisField, (a, b) => a.Position == b.Position && a.Velocity == b.Velocity).All(ok => ok),
                "JetBias=0 时不使用喷射主方向，改变 JetDirection 不影响输出");

            // ── 2. 全锥喷射（JetBias=1，半角 30°） ────────────────────────────
            Vector3D rawAxis = new(0.3, 0.7, -0.2);
            Vector3D axis = rawAxis;
            axis.Normalize();
            const double halfAngleDegrees = 30.0;
            double cosHalf = Math.Cos(halfAngleDegrees * Math.PI / 180);
            BurstExplosionSettings cone = new()
            {
                Velocity = new BurstVelocityFieldSettings
                {
                    ParticleCount = 4096,
                    BaseSpeed = 8.0,
                    SpeedVariation = 0,
                    CenterJitter = 0,
                    JetBias = 1.0,
                    JetDirection = rawAxis,
                    JetConeHalfAngleDegrees = halfAngleDegrees,
                },
            };
            IReadOnlyList<ParticleState> coneField = generator.Generate(cone, seed: 42);
            bool insideCone = true;
            bool coneUnitSpeed = true;
            double minDot = double.MaxValue, maxDot = -1, dotSum = 0;
            int innerCone = 0;
            double cosInner = Math.Cos(10 * Math.PI / 180);
            for (int i = 0; i < coneField.Count; i++)
            {
                ParticleState particle = coneField[i];
                coneUnitSpeed &= Math.Abs(particle.Velocity.Length - 8.0) < 1e-9;
                Vector3D direction = particle.Velocity / 8.0;
                double dot = Vector3D.DotProduct(direction, axis);
                minDot = Math.Min(minDot, dot);
                maxDot = Math.Max(maxDot, dot);
                dotSum += dot;
                insideCone &= dot >= cosHalf - 1e-12;
                if (dot >= cosInner)
                {
                    innerCone++;
                }
            }
            double meanCos = dotSum / coneField.Count;
            double expectedMeanCos = (1 + cosHalf) / 2;
            double maxAngle = Math.Acos(Math.Clamp(minDot, -1, 1)) * 180 / Math.PI;
            double minAngle = Math.Acos(Math.Clamp(maxDot, -1, 1)) * 180 / Math.PI;
            double innerFraction = innerCone / (double)coneField.Count;
            double innerExpected = (1 - cosInner) / (1 - cosHalf);
            checks.That(coneField.Count == 4096 && coneUnitSpeed && insideCone, "JetBias=1 时全部方向落在 30° 喷射锥内且速度大小正确");
            checks.That(maxAngle <= halfAngleDegrees + 1e-6 && maxAngle > 29.0 && minAngle < 20.0,
                "喷射方向覆盖到锥边缘且不是所有粒子都挤在轴心", $"angle=[{minAngle:F2},{maxAngle:F2}]");
            checks.That(Math.Abs(meanCos - expectedMeanCos) < 0.005, "锥内 cosθ 均匀分布（按立体角采样，无极点聚集）",
                $"meanCos={meanCos:F5} expected={expectedMeanCos:F5}");
            checks.That(Math.Abs(innerFraction - innerExpected) < 0.03, "锥内 10° 内层占比符合立体角比例",
                $"inner={innerFraction:F4} expected={innerExpected:F4}");

            // ── 3. 混合偏置（JetBias=0.35，半角 30°） ─────────────────────────
            const double bias = 0.35;
            BurstExplosionSettings mixed = cone with
            {
                Velocity = cone.Velocity with
                {
                    JetBias = bias,
                    JetDirection = new Vector3D(0, 1, 0),
                },
            };
            IReadOnlyList<ParticleState> mixedField = generator.Generate(mixed, seed: 42);
            Vector3D mixedAxis = new(0, 1, 0);
            int mixedInside = 0;
            double mixedDotSum = 0;
            for (int i = 0; i < mixedField.Count; i++)
            {
                Vector3D direction = mixedField[i].Velocity / 8.0;
                double dot = Vector3D.DotProduct(direction, mixedAxis);
                mixedDotSum += dot;
                if (dot >= cosHalf)
                {
                    mixedInside++;
                }
            }
            double mixedInsideFraction = mixedInside / (double)mixedField.Count;
            double mixedExpectedFraction = bias + (1 - bias) * (1 - cosHalf) / 2;
            double mixedMeanDot = mixedDotSum / mixedField.Count;
            double mixedExpectedMeanDot = bias * expectedMeanCos;
            checks.That(Math.Abs(mixedInsideFraction - mixedExpectedFraction) < 0.03,
                "JetBias 为中间值时锥内粒子占比符合混合概率公式",
                $"inside={mixedInsideFraction:F4} expected={mixedExpectedFraction:F4}");
            checks.That(Math.Abs(mixedMeanDot - mixedExpectedMeanDot) < 0.03 && mixedInsideFraction > 0.3 && mixedInsideFraction < 0.5,
                "混合偏置同时保留锥内喷射与大量锥外火花，整体方向向主方向偏移",
                $"meanDot={mixedMeanDot:F4} expected={mixedExpectedMeanDot:F4}");

            // ── 4. 速度随机波动与中心抖动 ──────────────────────────────────
            BurstExplosionSettings varied = isotropic with
            {
                Velocity = isotropic.Velocity with { SpeedVariation = 0.65, ParticleCount = 2048 },
            };
            IReadOnlyList<ParticleState> variedField = generator.Generate(varied, seed: 11);
            double minSpeed = double.MaxValue, maxSpeed = 0;
            HashSet<long> speedBuckets = new();
            bool speedInRange = true;
            for (int i = 0; i < variedField.Count; i++)
            {
                double speed = variedField[i].Velocity.Length;
                minSpeed = Math.Min(minSpeed, speed);
                maxSpeed = Math.Max(maxSpeed, speed);
                speedInRange &= speed >= 8.0 * 0.35 - 1e-9 && speed <= 8.0 * 1.65 + 1e-9;
                speedBuckets.Add((long)Math.Round(speed * 1000));
            }
            checks.That(speedInRange && minSpeed < 8.0 * 0.38 && maxSpeed > 8.0 * 1.6 && speedBuckets.Count > 500,
                "SpeedVariation=0.65 时速率在 [0.35,1.65]×BaseSpeed 内大幅错落分布",
                $"speed=[{minSpeed:F3},{maxSpeed:F3}] distinct={speedBuckets.Count}");

            BurstExplosionSettings centered = isotropic with
            {
                Velocity = isotropic.Velocity with { ParticleCount = 1024, CenterJitter = 0.05 },
            };
            IReadOnlyList<ParticleState> centeredField = generator.Generate(centered, seed: 5);
            IReadOnlyList<ParticleState> centeredRef = generator.Generate(centered with
                { Velocity = centered.Velocity with { CenterJitter = 0 } }, seed: 5);
            bool inBall = true, moved = false, velocityUnaffected = true;
            for (int i = 0; i < centeredField.Count; i++)
            {
                inBall &= centeredField[i].Position.Length <= 0.05 + 1e-9;
                moved |= centeredField[i].Position.Length > 0.01;
                velocityUnaffected &= (centeredField[i].Velocity - centeredRef[i].Velocity).Length < 1e-12;
            }
            checks.That(inBall && moved && velocityUnaffected, "CenterJitter 将初始位置限制在均匀球内（不全在原点）且不改变初速度方向与大小");

            // ── 5. 确定性 ──────────────────────────────────────────────────
            BurstExplosionSettings defaultSettings = new();
            IReadOnlyList<ParticleState> defaultA = generator.Generate(defaultSettings, seed: 42);
            IReadOnlyList<ParticleState> defaultB = generator.Generate(defaultSettings, seed: 42);
            IReadOnlyList<ParticleState> defaultC = generator.Generate(defaultSettings, seed: 43);
            checks.That(defaultA.Count == 256 && defaultA.Zip(defaultB, (a, b) => a.Position == b.Position && a.Velocity == b.Velocity).All(ok => ok)
                && defaultA.Zip(defaultC, (a, b) => a.Velocity != b.Velocity).Any(ok => ok),
                "默认配置 ParticleCount=256，同 seed 可复现、不同 seed 产生不同速度场");

            // ── 6. 非法参数 ────────────────────────────────────────────────
            checks.That(FireworkThrows<ArgumentNullException>(() => generator.Generate(null, 1)), "配置为 null 抛 ArgumentNullException");
            checks.That(FireworkThrows<ArgumentNullException>(() => generator.Generate(defaultSettings with { Velocity = null }, 1)), "Velocity 为 null 抛 ArgumentNullException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(isotropic with { Velocity = isotropic.Velocity with { ParticleCount = 0 } }, 1)), "ParticleCount<=0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(isotropic with { Velocity = isotropic.Velocity with { BaseSpeed = 0 } }, 1)), "BaseSpeed<=0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(isotropic with { Velocity = isotropic.Velocity with { BaseSpeed = double.NaN } }, 1)), "BaseSpeed 非有限抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(isotropic with { Velocity = isotropic.Velocity with { SpeedVariation = -0.1 } }, 1)), "SpeedVariation<0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(isotropic with { Velocity = isotropic.Velocity with { SpeedVariation = 1 } }, 1)), "SpeedVariation>=1 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(isotropic with { Velocity = isotropic.Velocity with { CenterJitter = -0.1 } }, 1)), "CenterJitter<0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(isotropic with { Velocity = isotropic.Velocity with { JetBias = -0.1 } }, 1)), "JetBias<0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(isotropic with { Velocity = isotropic.Velocity with { JetBias = 1.1 } }, 1)), "JetBias>1 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(cone with { Velocity = cone.Velocity with { JetConeHalfAngleDegrees = -1 } }, 1)), "JetConeHalfAngleDegrees<0 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(cone with { Velocity = cone.Velocity with { JetConeHalfAngleDegrees = 181 } }, 1)), "JetConeHalfAngleDegrees>180 抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => generator.Generate(cone with { Velocity = cone.Velocity with { JetConeHalfAngleDegrees = double.NaN } }, 1)), "JetConeHalfAngleDegrees 非有限抛 ArgumentOutOfRangeException");
            checks.That(FireworkThrows<ArgumentException>(() => generator.Generate(cone with { Velocity = cone.Velocity with { JetDirection = default } }, 1)), "零向量 JetDirection 抛 ArgumentException");
            checks.That(FireworkThrows<ArgumentException>(() => generator.Generate(cone with { Velocity = cone.Velocity with { JetDirection = new Vector3D(double.NaN, 0, 0) } }, 1)), "非有限 JetDirection 抛 ArgumentException");

            // ── 7. 仿真、寿命与阶段曲线 ────────────────────────────────────
            BurstExplosionSimulation simulation = BurstExplosionSimulation.CreateDefault(new BurstExplosionSettings(), seed: 42);
            ParticleState initialZero = simulation.Particles[0];
            checks.That(simulation.Particles.Count == 256 && simulation.AliveCount == 256, "默认爆裂粒子场粒子数 256 且初始全部存活");
            simulation.Update(0.1);
            ParticleState movedZero = simulation.Particles[0];
            checks.That(movedZero.Age > 0, "Update 推进存活粒子 Age");
            simulation.Update(0);
            simulation.Update(-1);
            checks.That(simulation.Particles[0].Position == movedZero.Position && simulation.Particles[0].Velocity == movedZero.Velocity && simulation.Particles[0].Age == movedZero.Age,
                "仿真 Update(dt<=0) 不改变状态");
            simulation.Reset();
            checks.That(simulation.Particles[0].Position == initialZero.Position && simulation.Particles[0].Velocity == initialZero.Velocity && simulation.Particles[0].Age == 0,
                "Reset 按原 seed 恢复同一初始场");

            BurstExplosionSettings shortLife = new()
            {
                Velocity = new BurstVelocityFieldSettings { ParticleCount = 64, JetBias = 0 },
                Motion = new ParticleMotionSettings { Lifetime = 0.5 },
            };
            BurstExplosionSimulation lifetimeSimulation = BurstExplosionSimulation.CreateDefault(shortLife, seed: 3);
            lifetimeSimulation.Update(0.25);
            checks.That(lifetimeSimulation.AliveCount == 64, "寿命未到时粒子全部存活");
            lifetimeSimulation.Update(0.25);
            checks.That(lifetimeSimulation.AliveCount == 0, "达到 Lifetime 后 AliveCount 归零");
            ParticleState dead = lifetimeSimulation.Particles[0];
            lifetimeSimulation.Update(0.5);
            checks.That(lifetimeSimulation.Particles[0].Position == dead.Position && lifetimeSimulation.Particles[0].Velocity == dead.Velocity && lifetimeSimulation.Particles[0].Age == dead.Age,
                "死亡粒子位置与速度冻结不再推进");
            checks.That(FireworkThrows<ArgumentOutOfRangeException>(() => BurstExplosionSimulation.CreateDefault(
                new BurstExplosionSettings { Motion = new ParticleMotionSettings { Drag = -1 } }, 1)), "Drag<0 抛 ArgumentOutOfRangeException");

            // 阶段曲线：瞬间炸开 -> 错落飞散、阻尼减速 -> 重力下坠（默认配置 + 固定 seed）
            simulation.Reset();
            int frame = 0;
            double d0 = FireworkMeanHorizontalRadius(simulation.Particles);
            double h10 = 0, y10 = 0, s10 = 0;
            double h36 = 0, y36 = 0, s36 = 0;
            double h120 = 0, y120 = 0, s120 = 0;
            double spreadAt36 = 0;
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
                    double minR = double.MaxValue, maxR = 0;
                    foreach (ParticleState particle in simulation.Particles)
                    {
                        double r = Math.Sqrt(particle.Position.X * particle.Position.X + particle.Position.Z * particle.Position.Z);
                        minR = Math.Min(minR, r);
                        maxR = Math.Max(maxR, r);
                    }
                    spreadAt36 = maxR - minR;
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
            checks.That(earlyRate > lateRate && h120 > h36 && h36 > d0, "爆裂粒子瞬间快速向外炸开、随后扩张速率衰减",
                $"early={earlyRate:F3} late={lateRate:F3} h=[{d0:F3},{h10:F3},{h36:F3},{h120:F3}]");
            checks.That(s10 > s36 && s36 > s120 && Math.Abs(s120 / s10 - Math.Exp(-1.8 * 1.9)) < 1e-9,
                "水平速度按指数阻尼衰减且不受重力影响", $"speedH=[{s10:F3},{s36:F3},{s120:F3}]");
            checks.That(y120 < y36 && y36 < y10 && y120 < -0.2, "后期粒子受重力作用向 -Y 沉降",
                $"y=[{y10:F3},{y36:F3},{y120:F3}]");
            checks.That(spreadAt36 > 1.0, "t=0.60s 时粒子水平距离分布明显参差（内外层火花错落而非规整球壳）",
                $"spread={spreadAt36:F3}");

            Console.WriteLine($"[示例] 爆裂/喷射：ParticleCount={simulation.Particles.Count}，t=0.10s 水平均半径={h10:F3} 平均水平速度={s10:F3} 平均Y={y10:F3}；");
            Console.WriteLine($"[示例] t=0.60s 水平均半径={h36:F3} 平均水平速度={s36:F3} 平均Y={y36:F3} 径向极差={spreadAt36:F3}；t=2.00s 水平均半径={h120:F3} 平均水平速度={s120:F3} 平均Y={y120:F3}，存活={simulation.AliveCount}");

            return checks.Finish("firework-burst-radial-field");
        }
    }
}
