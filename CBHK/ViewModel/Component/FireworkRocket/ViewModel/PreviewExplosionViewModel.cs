using CBHK.Model.Data;
using CBHK.Model.Generator.FireworkRokect;
using CBHK.Utility.Visual;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace CBHK.ViewModel.Component.FireworkRocket
{
    public partial class PreviewExplosionViewModel : ObservableObject
    {
        #region Field
        /// <summary>
        /// 烟花粒子尺寸
        /// </summary>
        double particleScale = 0.5;
        /// <summary>
        /// 烟上升高度倍率
        /// </summary>
        public int FireworkFlyHeight = 10;
        /// <summary>
        /// 烟花爆炸持续时间
        /// </summary>
        double fireworkExplosionDuration = 0.1;
        /// <summary>
        /// 烟花爆炸粒子渲染组，Viewport3D 里的 ModelVisual3D 绑定到它
        /// </summary>
        public Model3DGroup ParticleContainer { get; }
        /// <summary>
        /// 预览窗口的摄像机位置，整段预览里保持不动，由 UpdateCameraFrame 按场景跨度算出来
        /// </summary>
        public TranslateTransform3D PreviewCamera { get; } = new();
        private FireworkExplosionDataContext context;
        #endregion

        #region Property
        [ObservableProperty]
        private string title = "预览烟花爆炸效果";

        /// <summary>
        /// 地面方块侧面纹理
        /// </summary>
        public BitmapImage GrassBlockSide { get; }
        /// <summary>
        /// 地面方块顶面纹理
        /// </summary>
        public BitmapImage GrassBlockTop { get; }
        /// <summary>
        /// 烟花火箭纹理
        /// </summary>
        public BitmapImage FireworkImage { get; }

        /// <summary>
        /// 烟花火箭模型的位置，上升动画作用在这个变换上
        /// </summary>
        public TranslateTransform3D FireworkModel { get; } = new() { OffsetX = 1.5, OffsetY = 1, OffsetZ = 1.5 };
        #endregion

        #region Method
        /// <summary>
        /// 用当前分页的烟花数据构造预览视图模型
        /// </summary>
        public PreviewExplosionViewModel(FireworkExplosionDataContext context)
        {
            this.context = context;
            //每次预览都重建粒子容器，否则上一次的粒子会留在场景里
            ParticleContainer = new Model3DGroup();

            //预览窗口自己的场景对象回填给数据上下文，动画流程统一从上下文读取
            context.FireworkModel = FireworkModel;
            context.Camera = PreviewCamera;
            context.FireworkFlyHeight = FireworkFlyHeight;
            UpdateCameraFrame();

            string imageRoot = AppDomain.CurrentDomain.BaseDirectory + @"Resource\Configs\FireworkRocket\Image\";
            GrassBlockSide = new BitmapImage(new Uri(imageRoot + "grass_block_side.png", UriKind.Absolute));
            GrassBlockTop = new BitmapImage(new Uri(imageRoot + "grass_block_top.png", UriKind.Absolute));
            FireworkImage = new BitmapImage(new Uri(imageRoot + "firework_rocket.png", UriKind.Absolute));
        }

        /// <summary>
        /// 按场景跨度摆放摄像机：整段预览里镜头不动，草地、火箭上升和爆炸都留在画面内
        /// </summary>
        private void UpdateCameraFrame()
        {
            double flyHeight = FireworkFlyHeight * (context.Duration <= 0 ? 1 : context.Duration);
            //爆炸半径随形状变化，按最大的一档留边，换形状时画面不会裁掉粒子
            double explosionRadius = context.Shape == FireworkExplosionShape.BigBall ? 4 : 2.5;
            //场景从草地底面 y=0 一直到爆炸顶端
            double sceneTop = 1 + flyHeight + explosionRadius;
            double sceneCenterY = sceneTop / 2;
            //镜头俯视 45°，世界 Y 方向 1 个单位在屏幕竖轴上只占 0.8165 个单位；
            //0.8284 = 2*tan(22.5°) 是 FieldOfView=45 的竖直视野跨度，据此反推镜头到爆炸中心的距离
            double distance = Math.Max(9, sceneTop * 0.8165 / 0.8284 + 3);
            //镜头方向是 (-1,-1,-1)，沿这个方向退开 distance 就是每个轴各退 distance/sqrt(3)
            double offset = distance / Math.Sqrt(3);
            PreviewCamera.OffsetX = 1.5 + offset;
            PreviewCamera.OffsetY = sceneCenterY + offset;
            PreviewCamera.OffsetZ = 1.5 + offset;
        }

        /// <summary>
        /// 启动上升与爆炸动画，窗口显示后调用
        /// </summary>
        public void StartPreview()
        {
            #region 初始化动画
            //镜头是静的，让火箭自己从草地顶面升到爆炸中心，观众才看得出高度差
            DoubleAnimation fireworkRocketAnimation = new()
            {
                From = 1,
                By = context.FireworkFlyHeight * (context.Duration <= 0 ? 1 : context.Duration),
                Duration = new Duration(TimeSpan.FromSeconds(0.5)),
                AutoReverse = false,
                //停在上限而不是回弹，否则火箭会在爆炸的同一帧掉回地面
                FillBehavior = FillBehavior.HoldEnd
            };
            #endregion

            #region 执行动画
            //上升结束就是爆炸开始的时刻，两段动画靠 Completed 串起来，不用定时器猜时间
            fireworkRocketAnimation.Completed += FireworkExploded;
            context.FireworkModel.BeginAnimation(TranslateTransform3D.OffsetYProperty, fireworkRocketAnimation);
            #endregion
        }

        /// <summary>
        /// 从颜色面板里随机取一个颜色，面板为空时退回白色
        /// </summary>
        private static Color PickParticleColor(IList<Border> colors, Random random)
        {
            if (colors.Count == 0)
                return Colors.White;
            return colors[random.Next(colors.Count)].Background is SolidColorBrush brush ? brush.Color : Colors.White;
        }

        /// <summary>
        /// 斐波那契网格采样算法，用于生成球状烟花爆炸粒子的坐标
        /// </summary>
        /// <param name="count">需要生成的坐标数量</param>
        /// <param name="r">球体半径</param>
        /// <returns></returns>
        public static List<Vector3D> GenerateFibonacciSphere(int count, double r)
        {
            List<Vector3D> points = [];
            float phi = (float)(Math.PI * (3 - Math.Sqrt(5))); // 黄金角
            float y;
            float radius;
            float theta;

            for (int i = 0; i < count; i++)
            {
                y = 1 - (i / (float)(count - 1)) * 2; // y值在[-1, 1]之间
                radius = (float)Math.Sqrt(1 - y * y); // 半径

                theta = phi * i; // 角度

                double x = (float)Math.Cos(theta) * radius * r;
                double z = (float)Math.Sin(theta) * radius * r;

                points.Add(new Vector3D(x, y * r, z));
            }
            return points;
        }

        /// <summary>
        /// 五角星算法，生成三个相互之间夹角一致位置重叠的五角星
        /// </summary>
        /// <param name="numPoints"></param>
        /// <param name="innerAngle"></param>
        /// <param name="center"></param>
        /// <param name="size"></param>
        /// <returns></returns>
        public static List<Vector3D> GenerateStars(int numPoints, double outerRadius, double innerRadius)
        {
            List<Vector3D> vertices = [];
            float angleStep = (float)(Math.PI * 2 / numPoints);
            float angle = (float)(-Math.PI / 2);

            for (int i = 0; i < numPoints; i++)
            {
                // Outer vertex
                vertices.Add(new Vector3D(outerRadius * Math.Cos(angle), outerRadius * Math.Sin(angle), 0));
                angle += angleStep / 2;

                // Inner vertex
                vertices.Add(new Vector3D(innerRadius * Math.Cos(angle), innerRadius * Math.Sin(angle), 0));
                angle += angleStep / 2;
            }

            return vertices;
        }

        /// <summary>
        /// 生成苦力怕面部样式的表面坐标
        /// </summary>
        /// <param name="numPoints"></param>
        /// <param name="radius"></param>
        /// <returns></returns>
        public List<Vector3D> GetCreeperFaceRandom(int numPoints, double radius)
        {
            List<Vector3D> result = [];

            return result;
        }
        #endregion

        #region Event
        /// <summary>
        /// 执行烟花爆炸
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public async void FireworkExploded(object sender, EventArgs e)
        {
            if (!Application.Current.Dispatcher.CheckAccess())
            {
                await Application.Current.Dispatcher.InvokeAsync(() => FireworkExploded(sender, e));
                return;
            }

            #region 获取相关引用、实例化网格模型
            //模型顶点、顶点索引、纹理uv坐标数据
            MeshGeometry3D meshGeometry3D = new()
            {
                Positions = [new(0, 0, 0), new(particleScale, 0, 0), new(particleScale, particleScale, 0), new(0, particleScale, 0)],
                TextureCoordinates = new PointCollection(new List<Point> { new(0, 1), new(1, 1), new(1, 0), new(0, 0) }),
                TriangleIndices = new Int32Collection(new List<int> { 0, 1, 2, 0, 2, 3 })
            };

            Random random = new();

            //爆炸中心的高度，镜头位置在 UpdateCameraFrame 里已经按整场跨度摆好，这里不再动它
            double flyHeight = FireworkFlyHeight * (context.Duration <= 0 ? 1 : context.Duration);
            #endregion

            //计算对应的图像点阵坐标
            List<Vector3D> results = [];
            switch (context.Shape)
            {
                case FireworkExplosionShape.Star:
                    //GenerateStars 每轮生成内外两个顶点，采样点数取半才能得到完整且不重叠的星形
                    results = GenerateStars(context.ParticleCount / 2, 2.5, 0.95);
                    break;
                case FireworkExplosionShape.SmallBall:
                    {
                        results = GenerateFibonacciSphere(context.ParticleCount, 2);
                        break;
                    }
                case FireworkExplosionShape.BigBall:
                    {
                        results = GenerateFibonacciSphere(context.ParticleCount, 4);
                        break;
                    }
                case FireworkExplosionShape.Creeper:
                    {
                        //results = FireworkRocketViewModel.GenerateCreeperFace(context.ParticleCount, 4);
                        break;
                    }
                case FireworkExplosionShape.None:
                    {
                        //results = FireworkRocketViewModel.GenerateNone(context.ParticleCount, 4);
                        break;
                    }
            }
            if (results.Count == 0)
                results = GenerateFibonacciSphere(context.ParticleCount, 2.5);

            for (int i = 0; i < results.Count; i++)
            {
                Vector3D randomPos = results[i];

                #region 处理平移、旋转、缩放等变换
                Transform3DGroup transform3DGroup = new();
                TranslateTransform3D translateTransform3D = new()
                {
                    OffsetX = 1.5,
                    OffsetY = 1 + flyHeight,
                    OffsetZ = 1.5
                };
                ScaleTransform3D scaleTransform3D = new()
                {
                    ScaleX = 0.4,
                    ScaleY = 0.5,
                    ScaleZ = 0.5,
                    CenterX = meshGeometry3D.Bounds.X + meshGeometry3D.Bounds.SizeX / 2,
                    CenterY = meshGeometry3D.Bounds.Y + meshGeometry3D.Bounds.SizeY / 2,
                    CenterZ = meshGeometry3D.Bounds.Z + meshGeometry3D.Bounds.SizeZ / 2,
                };
                transform3DGroup.Children.Add(scaleTransform3D);
                transform3DGroup.Children.Add(translateTransform3D);
                #endregion

                #region 应用模型，设置几何数据和材质数据、执行爆炸动画
                //粒子是自发光体，用发光材质才留得住纹理的明暗层次，漫反射材质会被环境光和方向光叠加成白团
                EmissiveMaterial material = new(ParticleTextureFactory.GetBrush(PickParticleColor(context.MainColorList, random)));
                GeometryModel3D geometryModel3D = new()
                {
                    Geometry = meshGeometry3D,
                    Material = material,
                    BackMaterial = material
                };
                DoubleAnimation posXAnimation = new()
                {
                    From = 1.5,
                    By = randomPos.X,
                    AutoReverse = false,
                    Duration = new Duration(TimeSpan.FromSeconds(fireworkExplosionDuration))
                };
                DoubleAnimation posYAnimation = new()
                {
                    From = 1 + flyHeight,
                    By = randomPos.Y,
                    AutoReverse = false,
                    Duration = new Duration(TimeSpan.FromSeconds(fireworkExplosionDuration))
                };
                DoubleAnimation posZAnimation = new()
                {
                    From = 1.5,
                    By = randomPos.Z,
                    AutoReverse = false,
                    Duration = new Duration(TimeSpan.FromSeconds(fireworkExplosionDuration))
                };
                geometryModel3D.Transform = transform3DGroup;
                ParticleContainer.Children.Add(geometryModel3D);
                translateTransform3D.BeginAnimation(TranslateTransform3D.OffsetXProperty, posXAnimation);
                translateTransform3D.BeginAnimation(TranslateTransform3D.OffsetYProperty, posYAnimation);
                translateTransform3D.BeginAnimation(TranslateTransform3D.OffsetZProperty, posZAnimation);
                #endregion
            }

            if (context.FadeColorList.Count > 0)
            {
                //等待烟花爆炸动画结束，执行淡出动画
                await Task.Delay(TimeSpan.FromSeconds(fireworkExplosionDuration));
                FireworkPosAnimationCompleted();
            }
        }

        /// <summary>
        /// 执行烟花火箭的淡出效果
        /// </summary>
        private void FireworkPosAnimationCompleted()
        {
            if (context.FadeColorList.Count == 0)
                return;
            Random random = new();
            //容器里就是本轮实际生成的粒子，按实际数量遍历，不会越界也不会漏粒子
            for (int i = 0; i < ParticleContainer.Children.Count; i++)
            {
                if (ParticleContainer.Children[i] is not GeometryModel3D geometryModel3D
                    || geometryModel3D.Transform is not Transform3DGroup transform3DGroup
                    || transform3DGroup.Children[^1] is not TranslateTransform3D translateTransform3D)
                    continue;

                #region 处理烟花粒子缓降和淡出颜色变换动画
                DoubleAnimation posYAnimation = new()
                {
                    From = translateTransform3D.OffsetY,
                    By = -0.5,
                    AutoReverse = false,
                    Duration = new Duration(TimeSpan.FromSeconds(0.5))
                };
                #endregion

                #region 处理淡出颜色变换
                geometryModel3D.Material = new EmissiveMaterial(ParticleTextureFactory.GetBrush(PickParticleColor(context.FadeColorList, random)));
                translateTransform3D.BeginAnimation(TranslateTransform3D.OffsetYProperty, posYAnimation);
                #endregion
            }
        }
        #endregion
    }
}