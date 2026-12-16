using CBHK.Model.Generator.ArmorStand;

namespace CBHK.Model.Preview
{
    /// <summary>
    /// 盔甲架外观开关打包成一份：ShowArms / NoBasePlate / Invisible / Small / Glowing 五个开关一次交给场景，
    /// 不再各开一个 Set 方法。由 NBT 页的 <see cref="EntityFlags"/> 摊平而来。
    /// </summary>
    public readonly record struct StandAppearance(
        bool ShowArms,
        bool ShowBasePlate,
        bool HideStand,
        bool Small,
        bool Glowing)
    {
        /// <summary>全开的旧行为：双臂、底盘都在，正常尺寸，不发光。上层未下发开关时场景保持这个样子。</summary>
        public static StandAppearance Default => new(true, true, false, false, false);

        /// <summary>NBT 开关摊平成场景外观：ShowArms 直通、NoBasePlate 取反成 ShowBasePlate、Invisible 即 HideStand。</summary>
        public static StandAppearance From(EntityFlags flags)
        {
            return new StandAppearance(
                ShowArms: flags.IsOn("ShowArms"),
                ShowBasePlate: !flags.IsOn("NoBasePlate"),
                HideStand: flags.IsOn("Invisible"),
                Small: flags.IsOn("Small"),
                Glowing: flags.IsOn("Glowing"));
        }
    }
}
