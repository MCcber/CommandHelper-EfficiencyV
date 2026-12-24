using System;
using System.Windows.Media.Media3D;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 欧拉角，单位为度，轴序固定 X→Y→Z（先绕 X、再绕 Y、最后绕 Z，与 <see cref="Transform3DGroup"/> 依次放三个轴的旋转等价）。
    /// <para>
    /// 与 <see cref="CBHK.Model.Generator.ArmorStand.EulerAngles"/> 不同，这里不绑定盔甲架：它只是 <see cref="MatrixDecomposer"/> 的输出类型。
    /// </para>
    /// </summary>
    public readonly record struct EulerDegrees(double X, double Y, double Z)
    {
        /// <summary>三个轴都是 0 度。</summary>
        public static EulerDegrees Zero => default;

        public override string ToString() => $"{X}, {Y}, {Z}";
    }

    /// <summary>
    /// <see cref="Matrix3D"/> 的仿射分解结果。各字段的语义与归一化约定见 <see cref="MatrixDecomposer"/>。
    /// <para>
    /// 字段顺序与展示实体 NBT 的分解形式一致：<c>translation</c>、<c>left_rotation</c>、<c>scale</c>、<c>right_rotation</c>。
    /// 注意列向量约定下变换为 <c>T · R_left · S · R_right</c>，而 WPF 的 <see cref="Matrix3D"/> 是行向量约定，
    /// 其线性部分是 <c>R_right · S · R_left</c>；直接按本对象 <see cref="Recompose"/> 重组即可，不必自己推顺序。
    /// </para>
    /// </summary>
    public sealed record MatrixDecomposition(
        Vector3D Translation,
        Quaternion LeftRotation,
        Vector3D Scale,
        Quaternion RightRotation,
        EulerDegrees Euler,
        bool IsGimbalLock)
    {
        /// <summary>按分解结果重组回 WPF 的 <see cref="Matrix3D"/>，应与输入矩阵一致（数值误差内）。</summary>
        public Matrix3D Recompose() => MatrixDecomposer.Compose(Translation, LeftRotation, Scale, RightRotation);
    }

    /// <summary>
    /// 在 WPF 的 <see cref="Matrix3D"/> 与欧拉角、<c>left_rotation</c>/<c>scale</c>/<c>right_rotation</c> 之间互转。
    /// <para>
    /// <b>矩阵约定。</b>WPF 的 <see cref="Matrix3D"/> 是行向量约定（点 <c>p' = p · M</c>，平移放在 <see cref="Matrix3D.OffsetX"/>、
    /// <see cref="Matrix3D.OffsetY"/>、<see cref="Matrix3D.OffsetZ"/>），右手系。旋转矩阵以 <see cref="RotateTransform3D"/> 和
    /// <see cref="QuaternionRotation3D"/> 实际生成的值为准；四元数使用 WPF 的 <see cref="Quaternion"/>（分量顺序 X、Y、Z、W）。
    /// </para>
    /// <para>
    /// <b>欧拉角。</b>轴序固定 X→Y→Z，<c>R = Rx · Ry · Rz</c>（行向量数值矩阵相乘），与 <see cref="Transform3DGroup"/> 里依次
    /// 放 X、Y、Z 三个 <see cref="RotateTransform3D"/> 的结果一致。反解范围：X、Z 在 (-180°, 180°]，Y 在 [-90°, 90°]；
    /// 万向锁（|Y| 接近 90°）时取 Z = 0°，由 X 吸收差值。分解结果里的 <see cref="MatrixDecomposition.Euler"/> 描述的是
    /// 整体旋转因子（下面第 3 条的 <c>R_right · R_left</c>），不是单独 <c>left_rotation</c> 的角。
    /// </para>
    /// <para>
    /// <b>左右旋转与缩放。</b>展示实体列向量约定下 <c>M = T · R_left · S · R_right</c>；对应 WPF 行向量矩阵的线性部分数值上
    /// <c>L = R_right · diag(scale) · R_left</c>。本类对 L 做 SVD：<c>L = U · Σ · Vᵀ</c>，取 <c>RightRotation</c> 为 U、
    /// <c>LeftRotation</c> 为 Vᵀ 对应的四元数、<c>Scale</c> 为奇异值。四元数分量 (x, y, z, w) 与展示实体 NBT 的
    /// <c>left_rotation</c>/<c>right_rotation</c> 列表顺序相同。输入必须是仿射矩阵，否则抛 <see cref="ArgumentException"/>。
    /// </para>
    /// <para>
    /// <b>归一化约定。</b>
    /// 1. 奇异值按降序 σ₁ ≥ σ₂ ≥ σ₃ ≥ 0 排列；<c>Scale</c> 为 (σ₁, σ₂, σ₃)，仅当 det(L) &lt; 0 时第三分量取负
    ///    （镜像/负缩放统一归到最小奇异值的轴上）。
    /// 2. 奇异值小于 1e-7 × σ₁ 视为 0（秩亏；经 LᵀL 特征分解开方，零奇异值的数值噪声约 1e-8·σ₁）；线性部分全为 0 时左右旋转均为单位四元数、Scale 为 (0, 0, 0)。
    /// 3. 三个奇异值相对差都不超过 1e-9 时按均匀缩放处理：<c>RightRotation</c> 固定为单位四元数，全部旋转归
    ///    <c>LeftRotation</c>；det(L) &lt; 0 时 Scale 为 (σ, σ, -σ)，<c>LeftRotation</c> 仍是正常旋转（det = +1）。
    /// 4. 四元数统一归一化为单位四元数；符号取 W &gt; 0，|W| ≤ 1e-12 时按 X、Y、Z 顺序取第一个非零分量为正
    ///    （同一旋转只保留一种符号）。单位四元数写作 (0, 0, 0, 1)。
    /// 5. 左右旋转还有离散四重自由度：把 RightRotation 的任意两列反向、同时把 LeftRotation 对应的两行反向，
    ///    乘积 <c>R_right · S · R_left</c> 不变（两者仍是正常旋转）。算法在四支候选中取 RightRotation 的 W 最大者，
    ///    W 并列时取 LeftRotation 的 W 更大者，仍并列按单位、绕 X、绕 Y、绕 Z 的顺序取先者；因此规范结果里
    ///    RightRotation 的 W 不小于 |X|、|Y|、|Z|（均匀缩放情形按第 3 条固定 RightRotation 为单位四元数）。
    /// 6. 恰有两个奇异值相等（非三者都相等）时，分解还有一参数连续自由度（绕重根轴的旋转可在左右之间转移）；
    ///    本算法不额外固定该参数，返回雅可比特征分解给出的确定性结果（同一输入重复调用结果一致，重组仍还原原矩阵）。
    ///    负缩放镜像且重根时同理。矩阵本身并不能唯一确定最初填写的左右四元数：若需要保留作者输入，应保存这些字段而不是只存矩阵。
    /// </para>
    /// </summary>
    public static class MatrixDecomposer
    {
        #region Field
        private const double AffineTolerance = 1e-12;
        private const double SingularValueTolerance = 1e-7;
        private const double SingularValueEqualTolerance = 1e-9;
        private const double QuaternionSignTolerance = 1e-12;
        private const double GimbalLockTolerance = 1e-9;
        private const int JacobiSweepLimit = 64;
        private const double RadiansToDegrees = 180.0 / Math.PI;
        private const double DegreesToRadians = Math.PI / 180.0;

        private static readonly Vector3D[] SeedAxes =
        [
            new Vector3D(1, 0, 0),
            new Vector3D(0, 1, 0),
            new Vector3D(0, 0, 1),
        ];
        #endregion

        #region 方法
        /// <summary>
        /// 把仿射 <see cref="Matrix3D"/> 分解为平移、左右旋转、缩放与欧拉角。约定与退化情况的处理见类型摘要。
        /// </summary>
        /// <exception cref="ArgumentException">矩阵不是仿射矩阵（M14/M24/M34 非 0 或 M44 非 1）。</exception>
        public static MatrixDecomposition Decompose(Matrix3D matrix)
        {
            if (!IsAffine(matrix))
            {
                throw new ArgumentException("只支持仿射矩阵：M14、M24、M34 必须为 0 且 M44 为 1。", nameof(matrix));
            }

            Mat3 linear = Mat3.FromMatrix3D(matrix);
            DecomposeLinear(linear, out Mat3 leftMatrix, out Mat3 rightMatrix, out Vector3D scale);
            Mat3 rotation = Mat3.Multiply(rightMatrix, leftMatrix);
            EulerDegrees euler = ExtractEuler(rotation, out bool gimbalLock);

            return new MatrixDecomposition(
                new Vector3D(matrix.OffsetX, matrix.OffsetY, matrix.OffsetZ),
                FromRotationMatrix(leftMatrix),
                scale,
                FromRotationMatrix(rightMatrix),
                euler,
                gimbalLock);
        }

        /// <summary>
        /// 按 <c>T · R_left · S · R_right</c>（列向量语义）重组为 WPF 的 <see cref="Matrix3D"/>。
        /// 与 <see cref="Decompose"/> 互逆；传入的四元数会先归一化，零四元数按单位四元数处理。
        /// </summary>
        public static Matrix3D Compose(Vector3D translation, Quaternion leftRotation, Vector3D scale, Quaternion rightRotation)
        {
            Mat3 leftMatrix = BuildRotationMatrix(leftRotation);
            Mat3 rightMatrix = BuildRotationMatrix(rightRotation);
            Mat3 linear = Mat3.Multiply(Mat3.Multiply(rightMatrix, Mat3.Diagonal(scale)), leftMatrix);
            return linear.ToMatrix3D(translation.X, translation.Y, translation.Z);
        }

        /// <summary>
        /// 把 X→Y→Z 顺序的欧拉角（度）转成纯旋转矩阵 <c>Rx · Ry · Rz</c>。
        /// </summary>
        public static Matrix3D FromEulerDegrees(EulerDegrees euler)
        {
            Mat3 rotation = Mat3.Multiply(
                Mat3.Multiply(RotationX(euler.X), RotationY(euler.Y)),
                RotationZ(euler.Z));
            return rotation.ToMatrix3D(0, 0, 0);
        }

        /// <summary>
        /// 从矩阵反解 X→Y→Z 欧拉角（度）。若矩阵带缩放或剪切，先按 <see cref="Decompose"/> 取整体旋转因子
        /// （最接近该线性部分的正常旋转），不会把缩放混进角度。
        /// </summary>
        public static EulerDegrees ToEulerDegrees(Matrix3D rotationMatrix)
        {
            return Decompose(rotationMatrix).Euler;
        }

        /// <summary>
        /// 把四元数转成 WPF 行向量约定的纯旋转 <see cref="Matrix3D"/>（与 <see cref="QuaternionRotation3D"/> 生成的矩阵一致）。
        /// 输入会先归一化，零四元数按单位四元数处理。
        /// </summary>
        public static Matrix3D ToRotationMatrix(Quaternion rotation)
        {
            return BuildRotationMatrix(rotation).ToMatrix3D(0, 0, 0);
        }
        #endregion

        #region 内部方法
        private static bool IsAffine(Matrix3D matrix)
        {
            return Math.Abs(matrix.M14) <= AffineTolerance
                && Math.Abs(matrix.M24) <= AffineTolerance
                && Math.Abs(matrix.M34) <= AffineTolerance
                && Math.Abs(matrix.M44 - 1) <= AffineTolerance;
        }

        /// <summary>
        /// 分解线性部分：L = right · diag(scale) · left（均为行向量数值矩阵，SVD 的约定见类摘要）。
        /// </summary>
        private static void DecomposeLinear(Mat3 linear, out Mat3 leftMatrix, out Mat3 rightMatrix, out Vector3D scale)
        {
            SymmetricEigen3(Mat3.Multiply(linear.Transpose(), linear), out double[] eigenValues, out Mat3 v);
            double s0 = Math.Sqrt(eigenValues[0]);
            double s1 = Math.Sqrt(eigenValues[1]);
            double s2 = Math.Sqrt(eigenValues[2]);

            double zeroTolerance = s0 > 0 ? s0 * SingularValueTolerance : 0;
            double a = s0 > zeroTolerance ? s0 : 0;
            double b = s1 > zeroTolerance ? s1 : 0;
            double c = s2 > zeroTolerance ? s2 : 0;

            if (a <= 0)
            {
                // 线性部分全零：旋转无从谈起，按单位旋转 + 零缩放。
                leftMatrix = Mat3.Identity;
                rightMatrix = Mat3.Identity;
                scale = default;
                return;
            }

            Vector3D[] vColumns = [v.Column(0), v.Column(1), v.Column(2)];
            Vector3D[] uColumns = new Vector3D[3];
            bool[] hasU = new bool[3];

            for (int i = 0; i < 3; i++)
            {
                double sigma = i == 0 ? a : i == 1 ? b : c;
                if (sigma <= 0)
                {
                    continue;
                }

                Vector3D candidate = linear.Multiply(vColumns[i]);
                candidate = Divide(candidate, sigma);
                for (int j = 0; j < i; j++)
                {
                    if (!hasU[j])
                    {
                        continue;
                    }
                    candidate = Subtract(candidate, Multiply(uColumns[j], Dot(uColumns[j], candidate)));
                }

                double length = Math.Sqrt(Dot(candidate, candidate));
                if (length <= 1e-6)
                {
                    continue;
                }
                uColumns[i] = Divide(candidate, length);
                hasU[i] = true;
            }

            for (int i = 0; i < 3; i++)
            {
                if (hasU[i])
                {
                    continue;
                }
                uColumns[i] = CompleteOrthogonalAxis(uColumns, hasU, i);
                hasU[i] = true;
            }

            Mat3 right = Mat3.FromColumns(uColumns[0], uColumns[1], uColumns[2]);
            double z = c;
            if (right.Determinant < 0)
            {
                // 镜像：把负号留给最小奇异值对应的轴，U 拉回行列式 +1 的正常旋转。
                Vector3D flipped = Negate(uColumns[2]);
                right = Mat3.FromColumns(uColumns[0], uColumns[1], flipped);
                z = -z;
            }

            Mat3 left = v.Transpose();

            if (IsUniform(a, b) && IsUniform(a, c))
            {
                // 均匀缩放：旋转唯一，归入 LeftRotation，RightRotation 固定为单位四元数。
                Mat3 orthogonal = linear.Scale(1.0 / a);
                if (linear.Determinant < 0)
                {
                    // orthogonal 是镜像（det = -1）：左乘 diag(1, 1, -1) 得到正常旋转，负号由 Scale.Z 承担。
                    Mat3 flipZ = new(1, 0, 0, 0, 1, 0, 0, 0, -1);
                    left = Mat3.Multiply(flipZ, orthogonal);
                    right = Mat3.Identity;
                    scale = new Vector3D(a, a, -a);
                }
                else
                {
                    left = orthogonal;
                    right = Mat3.Identity;
                    scale = new Vector3D(a, a, a);
                }
                leftMatrix = left;
                rightMatrix = right;
                return;
            }

            CanonicalizeSignedBranches(ref left, ref right);
            leftMatrix = left;
            rightMatrix = right;
            scale = new Vector3D(a, b, z);
        }

        /// <summary>
        /// 在四个等价的符号分支里按约定选一支：RightRotation 的 W 最大，其次 LeftRotation 的 W 最大。
        /// 每支都是 right · F、F · left，F 是行列式为 +1 的对角符号矩阵（单位、X/Y/Z 的 180° 旋转）。
        /// </summary>
        private static void CanonicalizeSignedBranches(ref Mat3 left, ref Mat3 right)
        {
            Mat3[] flips =
            [
                new Mat3(1, 0, 0, 0, 1, 0, 0, 0, 1),
                new Mat3(1, 0, 0, 0, -1, 0, 0, 0, -1),
                new Mat3(-1, 0, 0, 0, 1, 0, 0, 0, -1),
                new Mat3(-1, 0, 0, 0, -1, 0, 0, 0, 1),
            ];

            Mat3 bestLeft = left;
            Mat3 bestRight = right;
            Quaternion bestLeftRotation = FromRotationMatrix(bestLeft);
            Quaternion bestRightRotation = FromRotationMatrix(bestRight);

            for (int i = 1; i < flips.Length; i++)
            {
                Mat3 candidateLeft = Mat3.Multiply(flips[i], left);
                Mat3 candidateRight = Mat3.Multiply(right, flips[i]);
                Quaternion candidateLeftRotation = FromRotationMatrix(candidateLeft);
                Quaternion candidateRightRotation = FromRotationMatrix(candidateRight);

                bool better;
                if (candidateRightRotation.W > bestRightRotation.W + 1e-12)
                {
                    better = true;
                }
                else if (Math.Abs(candidateRightRotation.W - bestRightRotation.W) <= 1e-12
                    && candidateLeftRotation.W > bestLeftRotation.W + 1e-12)
                {
                    better = true;
                }
                else
                {
                    better = false;
                }

                if (better)
                {
                    bestLeft = candidateLeft;
                    bestRight = candidateRight;
                    bestLeftRotation = candidateLeftRotation;
                    bestRightRotation = candidateRightRotation;
                }
            }

            left = bestLeft;
            right = bestRight;
        }

        private static bool IsUniform(double a, double b)
        {
            double max = Math.Max(Math.Abs(a), Math.Abs(b));
            return max > 0 && Math.Abs(a - b) <= max * SingularValueEqualTolerance;
        }

        private static Vector3D CompleteOrthogonalAxis(Vector3D[] columns, bool[] hasColumn, int index)
        {
            Vector3D best = default;
            double bestLengthSquared = -1;
            foreach (Vector3D seed in SeedAxes)
            {
                Vector3D candidate = seed;
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        if (j != index && hasColumn[j])
                        {
                            candidate = Subtract(candidate, Multiply(columns[j], Dot(columns[j], candidate)));
                        }
                    }
                }

                double lengthSquared = Dot(candidate, candidate);
                if (lengthSquared > bestLengthSquared)
                {
                    bestLengthSquared = lengthSquared;
                    best = candidate;
                }
            }

            return Normalize(best);
        }

        private static void SymmetricEigen3(Mat3 symmetric, out double[] values, out Mat3 vectors)
        {
            double[,] a = ToArray(symmetric);
            double[,] v = IdentityArray();
            double norm = 0;
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    norm = Math.Max(norm, Math.Abs(a[row, column]));
                }
            }

            if (norm > 0)
            {
                for (int sweep = 0; sweep < JacobiSweepLimit; sweep++)
                {
                    double offDiagonal = Math.Max(
                        Math.Abs(a[0, 1]),
                        Math.Max(Math.Abs(a[0, 2]), Math.Abs(a[1, 2])));
                    if (offDiagonal <= norm * 1e-15)
                    {
                        break;
                    }

                    RotateJacobi(ref a, ref v, 0, 1);
                    RotateJacobi(ref a, ref v, 0, 2);
                    RotateJacobi(ref a, ref v, 1, 2);
                }
            }

            double[] eigenValues =
            [
                Math.Max(0, a[0, 0]),
                Math.Max(0, a[1, 1]),
                Math.Max(0, a[2, 2]),
            ];

            for (int i = 0; i < 3; i++)
            {
                int best = i;
                for (int j = i + 1; j < 3; j++)
                {
                    if (eigenValues[j] > eigenValues[best])
                    {
                        best = j;
                    }
                }

                if (best != i)
                {
                    (eigenValues[i], eigenValues[best]) = (eigenValues[best], eigenValues[i]);
                    for (int row = 0; row < 3; row++)
                    {
                        (v[row, i], v[row, best]) = (v[row, best], v[row, i]);
                    }
                }
            }

            Vector3D x = new(v[0, 0], v[1, 0], v[2, 0]);
            Vector3D y = new(v[0, 1], v[1, 1], v[2, 1]);
            Vector3D z = new(v[0, 2], v[1, 2], v[2, 2]);
            Mat3 eigenVectors = Mat3.FromColumns(x, y, z);
            if (eigenVectors.Determinant < 0)
            {
                eigenVectors = Mat3.FromColumns(x, y, Negate(z));
            }

            values = eigenValues;
            vectors = eigenVectors;
        }

        private static void RotateJacobi(ref double[,] a, ref double[,] v, int p, int q)
        {
            double offDiagonal = a[p, q];
            if (Math.Abs(offDiagonal) <= 1e-300)
            {
                return;
            }

            double angle = 0.5 * Math.Atan2(2 * offDiagonal, a[p, p] - a[q, q]);
            double c = Math.Cos(angle);
            double s = Math.Sin(angle);
            double[,] rotation = IdentityArray();
            rotation[p, p] = c;
            rotation[p, q] = -s;
            rotation[q, p] = s;
            rotation[q, q] = c;

            double[,] rotationTranspose = TransposeArray(rotation);
            a = MultiplyArray(MultiplyArray(rotationTranspose, a), rotation);
            v = MultiplyArray(v, rotation);
        }

        private static double[,] ToArray(Mat3 matrix)
        {
            return new double[3, 3]
            {
                { matrix.M11, matrix.M12, matrix.M13 },
                { matrix.M21, matrix.M22, matrix.M23 },
                { matrix.M31, matrix.M32, matrix.M33 },
            };
        }

        private static double[,] IdentityArray()
        {
            return new double[3, 3]
            {
                { 1, 0, 0 },
                { 0, 1, 0 },
                { 0, 0, 1 },
            };
        }

        private static double[,] TransposeArray(double[,] matrix)
        {
            double[,] result = new double[3, 3];
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    result[row, column] = matrix[column, row];
                }
            }
            return result;
        }

        private static double[,] MultiplyArray(double[,] left, double[,] right)
        {
            double[,] result = new double[3, 3];
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    result[row, column] = left[row, 0] * right[0, column]
                        + left[row, 1] * right[1, column]
                        + left[row, 2] * right[2, column];
                }
            }
            return result;
        }

        /// <summary>
        /// 按 WPF 行向量约定把旋转矩阵转成四元数（与 <see cref="QuaternionRotation3D"/> 互逆），并做归一化与符号规范。
        /// </summary>
        private static Quaternion FromRotationMatrix(Mat3 r)
        {
            double x;
            double y;
            double z;
            double w;
            double trace = r.M11 + r.M22 + r.M33;

            if (trace > 0)
            {
                double s = Math.Sqrt(Math.Max(0, trace + 1)) * 2;
                w = 0.25 * s;
                x = (r.M23 - r.M32) / s;
                y = (r.M31 - r.M13) / s;
                z = (r.M12 - r.M21) / s;
            }
            else if (r.M11 > r.M22 && r.M11 > r.M33)
            {
                double s = Math.Sqrt(Math.Max(0, 1 + r.M11 - r.M22 - r.M33)) * 2;
                x = 0.25 * s;
                w = (r.M23 - r.M32) / s;
                y = (r.M12 + r.M21) / s;
                z = (r.M13 + r.M31) / s;
            }
            else if (r.M22 > r.M33)
            {
                double s = Math.Sqrt(Math.Max(0, 1 + r.M22 - r.M11 - r.M33)) * 2;
                y = 0.25 * s;
                w = (r.M31 - r.M13) / s;
                x = (r.M12 + r.M21) / s;
                z = (r.M23 + r.M32) / s;
            }
            else
            {
                double s = Math.Sqrt(Math.Max(0, 1 + r.M33 - r.M11 - r.M22)) * 2;
                z = 0.25 * s;
                w = (r.M12 - r.M21) / s;
                x = (r.M13 + r.M31) / s;
                y = (r.M23 + r.M32) / s;
            }

            return Canonicalize(new Quaternion(x, y, z, w));
        }

        private static Mat3 BuildRotationMatrix(Quaternion rotation)
        {
            Quaternion q = Canonicalize(rotation);
            double x = q.X;
            double y = q.Y;
            double z = q.Z;
            double w = q.W;
            double xx = x * x;
            double yy = y * y;
            double zz = z * z;
            double xy = x * y;
            double xz = x * z;
            double yz = y * z;
            double wx = w * x;
            double wy = w * y;
            double wz = w * z;

            return new Mat3(
                1 - 2 * (yy + zz), 2 * (xy + wz), 2 * (xz - wy),
                2 * (xy - wz), 1 - 2 * (xx + zz), 2 * (yz + wx),
                2 * (xz + wy), 2 * (yz - wx), 1 - 2 * (xx + yy));
        }

        private static Quaternion Canonicalize(Quaternion q)
        {
            double norm = Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
            if (norm <= 1e-15)
            {
                return new Quaternion(0, 0, 0, 1);
            }

            double x = q.X / norm;
            double y = q.Y / norm;
            double z = q.Z / norm;
            double w = q.W / norm;

            bool negate;
            if (Math.Abs(w) > QuaternionSignTolerance)
            {
                negate = w < 0;
            }
            else if (Math.Abs(x) > QuaternionSignTolerance)
            {
                negate = x < 0;
            }
            else if (Math.Abs(y) > QuaternionSignTolerance)
            {
                negate = y < 0;
            }
            else
            {
                negate = z < 0;
            }

            if (negate)
            {
                x = -x;
                y = -y;
                z = -z;
                w = -w;
            }

            return new Quaternion(x, y, z, w);
        }

        private static EulerDegrees ExtractEuler(Mat3 rotation, out bool gimbalLock)
        {
            double sinY = Math.Clamp(-rotation.M13, -1.0, 1.0);
            double y = Math.Asin(sinY);
            double cosY = Math.Sqrt(rotation.M11 * rotation.M11 + rotation.M12 * rotation.M12);
            double x;
            double z;

            if (cosY > GimbalLockTolerance)
            {
                gimbalLock = false;
                x = Math.Atan2(rotation.M23, rotation.M33);
                z = Math.Atan2(rotation.M12, rotation.M11);
            }
            else
            {
                gimbalLock = true;
                z = 0;
                x = rotation.M13 < 0
                    ? Math.Atan2(rotation.M21, rotation.M22)
                    : Math.Atan2(-rotation.M21, rotation.M22);
            }

            return new EulerDegrees(x * RadiansToDegrees, y * RadiansToDegrees, z * RadiansToDegrees);
        }

        private static Mat3 RotationX(double degrees)
        {
            double radians = degrees * DegreesToRadians;
            double c = Math.Cos(radians);
            double s = Math.Sin(radians);
            return new Mat3(
                1, 0, 0,
                0, c, s,
                0, -s, c);
        }

        private static Mat3 RotationY(double degrees)
        {
            double radians = degrees * DegreesToRadians;
            double c = Math.Cos(radians);
            double s = Math.Sin(radians);
            return new Mat3(
                c, 0, -s,
                0, 1, 0,
                s, 0, c);
        }

        private static Mat3 RotationZ(double degrees)
        {
            double radians = degrees * DegreesToRadians;
            double c = Math.Cos(radians);
            double s = Math.Sin(radians);
            return new Mat3(
                c, s, 0,
                -s, c, 0,
                0, 0, 1);
        }

        private static double Dot(Vector3D left, Vector3D right)
        {
            return left.X * right.X + left.Y * right.Y + left.Z * right.Z;
        }

        private static Vector3D Multiply(Vector3D value, double scale)
        {
            return new Vector3D(value.X * scale, value.Y * scale, value.Z * scale);
        }

        private static Vector3D Divide(Vector3D value, double divisor)
        {
            return new Vector3D(value.X / divisor, value.Y / divisor, value.Z / divisor);
        }

        private static Vector3D Subtract(Vector3D left, Vector3D right)
        {
            return new Vector3D(left.X - right.X, left.Y - right.Y, left.Z - right.Z);
        }

        private static Vector3D Negate(Vector3D value)
        {
            return new Vector3D(-value.X, -value.Y, -value.Z);
        }

        private static Vector3D Normalize(Vector3D value)
        {
            double length = Math.Sqrt(Dot(value, value));
            return length > 1e-12 ? Divide(value, length) : new Vector3D(0, 0, 0);
        }
        #endregion

        #region 数值矩阵
        /// <summary>私有 3×3 数值矩阵：只做普通矩阵运算，与 WPF 的行向量语义无关。</summary>
        private readonly struct Mat3
        {
            public readonly double M11;
            public readonly double M12;
            public readonly double M13;
            public readonly double M21;
            public readonly double M22;
            public readonly double M23;
            public readonly double M31;
            public readonly double M32;
            public readonly double M33;

            public Mat3(
                double m11, double m12, double m13,
                double m21, double m22, double m23,
                double m31, double m32, double m33)
            {
                M11 = m11;
                M12 = m12;
                M13 = m13;
                M21 = m21;
                M22 = m22;
                M23 = m23;
                M31 = m31;
                M32 = m32;
                M33 = m33;
            }

            public static Mat3 Identity => new(1, 0, 0, 0, 1, 0, 0, 0, 1);

            public double Determinant =>
                M11 * (M22 * M33 - M23 * M32)
                - M12 * (M21 * M33 - M23 * M31)
                + M13 * (M21 * M32 - M22 * M31);

            public static Mat3 FromMatrix3D(Matrix3D matrix)
            {
                return new Mat3(
                    matrix.M11, matrix.M12, matrix.M13,
                    matrix.M21, matrix.M22, matrix.M23,
                    matrix.M31, matrix.M32, matrix.M33);
            }

            public Matrix3D ToMatrix3D(double offsetX, double offsetY, double offsetZ)
            {
                return new Matrix3D(
                    M11, M12, M13, 0,
                    M21, M22, M23, 0,
                    M31, M32, M33, 0,
                    offsetX, offsetY, offsetZ, 1);
            }

            public static Mat3 FromColumns(Vector3D x, Vector3D y, Vector3D z)
            {
                return new Mat3(
                    x.X, y.X, z.X,
                    x.Y, y.Y, z.Y,
                    x.Z, y.Z, z.Z);
            }

            public static Mat3 Diagonal(Vector3D diagonal)
            {
                return new Mat3(
                    diagonal.X, 0, 0,
                    0, diagonal.Y, 0,
                    0, 0, diagonal.Z);
            }

            public static Mat3 Multiply(Mat3 left, Mat3 right)
            {
                return new Mat3(
                    left.M11 * right.M11 + left.M12 * right.M21 + left.M13 * right.M31,
                    left.M11 * right.M12 + left.M12 * right.M22 + left.M13 * right.M32,
                    left.M11 * right.M13 + left.M12 * right.M23 + left.M13 * right.M33,
                    left.M21 * right.M11 + left.M22 * right.M21 + left.M23 * right.M31,
                    left.M21 * right.M12 + left.M22 * right.M22 + left.M23 * right.M32,
                    left.M21 * right.M13 + left.M22 * right.M23 + left.M23 * right.M33,
                    left.M31 * right.M11 + left.M32 * right.M21 + left.M33 * right.M31,
                    left.M31 * right.M12 + left.M32 * right.M22 + left.M33 * right.M32,
                    left.M31 * right.M13 + left.M32 * right.M23 + left.M33 * right.M33);
            }

            /// <summary>矩阵乘列向量（普通代数意义）：用于 SVD 里 u = L · v / σ。</summary>
            public Vector3D Multiply(Vector3D column)
            {
                return new Vector3D(
                    M11 * column.X + M12 * column.Y + M13 * column.Z,
                    M21 * column.X + M22 * column.Y + M23 * column.Z,
                    M31 * column.X + M32 * column.Y + M33 * column.Z);
            }

            public Mat3 Transpose()
            {
                return new Mat3(
                    M11, M21, M31,
                    M12, M22, M32,
                    M13, M23, M33);
            }

            public Mat3 Scale(double scale)
            {
                return new Mat3(
                    M11 * scale, M12 * scale, M13 * scale,
                    M21 * scale, M22 * scale, M23 * scale,
                    M31 * scale, M32 * scale, M33 * scale);
            }

            public Vector3D Column(int index)
            {
                return index switch
                {
                    0 => new Vector3D(M11, M21, M31),
                    1 => new Vector3D(M12, M22, M32),
                    _ => new Vector3D(M13, M23, M33),
                };
            }
        }
        #endregion
    }
}
