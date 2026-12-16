namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 三个轴的欧拉角，单位为度，轴序固定为 X→Y→Z。
    /// 独立成类型是为了把"度"写在类型上：直接用三个 double 存角度，
    /// 半年后没人记得哪三个数是度、哪个轴先转。
    /// </summary>
    public readonly record struct EulerAngles(double X, double Y, double Z)
    {
        /// <summary>三个轴都是 0 度。盔甲架的初始姿态就是它。</summary>
        public static EulerAngles Zero => default;

        public bool IsZero => X == 0 && Y == 0 && Z == 0;

        public override string ToString() => $"{X}, {Y}, {Z}";
    }
}
