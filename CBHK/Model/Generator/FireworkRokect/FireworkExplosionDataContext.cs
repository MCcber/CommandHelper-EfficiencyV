using CBHK.Model.Data;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Media.Media3D;

namespace CBHK.Model.Generator.FireworkRokect
{
    public class FireworkExplosionDataContext
    {
        public FireworkExplosionShape Shape { get; set; } = FireworkExplosionShape.None;
        public int FireworkFlyHeight { get; set; } = 1000;
        public double Duration { get; set; } = 1.0;
        public TranslateTransform3D FireworkModel { get; set; }
        public TranslateTransform3D Camera { get; set; }
        public int ParticleCount { get; set; } = 100;
        /// <summary>
        /// 淡入颜色库
        /// </summary>
        public List<Border> MainColorList { get; set; } = [];
        /// <summary>
        /// 淡出颜色库
        /// </summary>
        public List<Border> FadeColorList { get; set; } = [];
    }
}
