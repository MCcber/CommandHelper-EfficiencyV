using CBHK.Model.Data;
using System.Collections.Generic;
using System.Windows.Media;

namespace CBHK.Model.Generator.FireworkRokect
{
    /// <summary>
    /// 打开烟花爆炸预览所需的参数快照，不依赖 WPF 控件。
    /// </summary>
    public class FireworkExplosionDataContext
    {
        public FireworkExplosionShape Shape { get; set; } = FireworkExplosionShape.None;
        public double Duration { get; set; } = 1.0;
        public int ParticleCount { get; set; } = 100;
        /// <summary>
        /// 是否启用闪烁：粒子成员在播放中随机消失与恢复
        /// </summary>
        public bool Flicker { get; set; }
        /// <summary>
        /// 是否启用拖尾：爆炸展开阶段复制静态拖尾粒子，淡出时仅原粒子下坠
        /// </summary>
        public bool Trail { get; set; }
        /// <summary>
        /// 淡入颜色库
        /// </summary>
        public List<Color> MainColorList { get; set; } = [];
        /// <summary>
        /// 淡出颜色库
        /// </summary>
        public List<Color> FadeColorList { get; set; } = [];
    }
}