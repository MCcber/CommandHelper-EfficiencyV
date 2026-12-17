using CBHK.Model.Generator.ArmorStand;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.Generic;
using System.ComponentModel;

namespace CBHK.ViewModel.Generator
{
    /// <summary>
    /// 姿态编辑：界面上十八根轴属性与 <see cref="PoseState"/> 之间唯一的双向映射。
    /// 视口拖拽通过 <see cref="PreviewPose"/> 写进来，界面滑块改轴属性，两边都从这里过，
    /// 命令写出与撤销快照也读同一份轴值。
    /// </summary>
    public partial class ArmorStandPoseEditor : ObservableObject
    {
        /// <summary>回填姿态时挡住"轴属性 → PreviewPose"的反向同步，否则十八个轴会互相覆盖。</summary>
        private bool syncing;

        /// <summary>同步进行中：轴属性是被 PreviewPose 或 Apply 推着走的，不算用户编辑。</summary>
        public bool IsSyncing => syncing;

        private float headX;
        public float HeadX
        {
            get => headX;
            set => SetProperty(ref headX, value);
        }
        private float headY;
        public float HeadY
        {
            get => headY;
            set => SetProperty(ref headY, value);
        }
        private float headZ;
        public float HeadZ
        {
            get => headZ;
            set => SetProperty(ref headZ, value);
        }
        private float bodyX;
        public float BodyX
        {
            get => bodyX;
            set => SetProperty(ref bodyX, value);
        }
        private float bodyY;
        public float BodyY
        {
            get => bodyY;
            set => SetProperty(ref bodyY, value);
        }
        private float bodyZ;
        public float BodyZ
        {
            get => bodyZ;
            set => SetProperty(ref bodyZ, value);
        }
        private float larmX;
        public float LArmX
        {
            get => larmX;
            set => SetProperty(ref larmX, value);
        }
        private float larmY;
        public float LArmY
        {
            get => larmY;
            set => SetProperty(ref larmY, value);
        }
        private float larmZ;
        public float LArmZ
        {
            get => larmZ;
            set => SetProperty(ref larmZ, value);
        }
        private float rarmX;
        public float RArmX
        {
            get => rarmX;
            set => SetProperty(ref rarmX, value);
        }
        private float rarmY;
        public float RArmY
        {
            get => rarmY;
            set => SetProperty(ref rarmY, value);
        }
        private float rarmZ;
        public float RArmZ
        {
            get => rarmZ;
            set => SetProperty(ref rarmZ, value);
        }
        private float llegX;
        public float LLegX
        {
            get => llegX;
            set => SetProperty(ref llegX, value);
        }
        private float llegY;
        public float LLegY
        {
            get => llegY;
            set => SetProperty(ref llegY, value);
        }
        private float llegZ;
        public float LLegZ
        {
            get => llegZ;
            set => SetProperty(ref llegZ, value);
        }
        private float rlegX;
        public float RLegX
        {
            get => rlegX;
            set => SetProperty(ref rlegX, value);
        }
        private float rlegY;
        public float RLegY
        {
            get => rlegY;
            set => SetProperty(ref rlegY, value);
        }
        private float rlegZ;
        public float RLegZ
        {
            get => rlegZ;
            set => SetProperty(ref rlegZ, value);
        }

        private PoseState previewPose = PoseState.Default;

        /// <summary>
        /// 当前姿态。它对外可写：视口拖拽时通过双向绑定把新角度写进来，
        /// 命令写出再从同一份轴值读，画面与输出不会各说各话。
        /// </summary>
        public PoseState PreviewPose
        {
            get => previewPose;
            set
            {
                if (!SetProperty(ref previewPose, value))
                {
                    return;
                }
                if (syncing)
                {
                    return;
                }

                // 视口拖拽只写这一处；命令写出读的是十八个轴属性，所以必须摊回去，
                // 否则拖完再生成，命令里还是旧姿态。
                syncing = true;
                try
                {
                    HeadX = (float)value.Head.X;
                    HeadY = (float)value.Head.Y;
                    HeadZ = (float)value.Head.Z;
                    BodyX = (float)value.Body.X;
                    BodyY = (float)value.Body.Y;
                    BodyZ = (float)value.Body.Z;
                    LArmX = (float)value.LeftArm.X;
                    LArmY = (float)value.LeftArm.Y;
                    LArmZ = (float)value.LeftArm.Z;
                    RArmX = (float)value.RightArm.X;
                    RArmY = (float)value.RightArm.Y;
                    RArmZ = (float)value.RightArm.Z;
                    LLegX = (float)value.LeftLeg.X;
                    LLegY = (float)value.LeftLeg.Y;
                    LLegZ = (float)value.LeftLeg.Z;
                    RLegX = (float)value.RightLeg.X;
                    RLegY = (float)value.RightLeg.Y;
                    RLegZ = (float)value.RightLeg.Z;
                }
                finally
                {
                    syncing = false;
                }
            }
        }

        #region 方法
        /// <summary>把界面上十八个滑块收拢成一份姿态。顺序与 <see cref="PoseState"/> 的部位顺序一致。</summary>
        public PoseState BuildPose()
        {
            return new PoseState(
                new EulerAngles(HeadX, HeadY, HeadZ),
                new EulerAngles(BodyX, BodyY, BodyZ),
                new EulerAngles(LArmX, LArmY, LArmZ),
                new EulerAngles(RArmX, RArmY, RArmZ),
                new EulerAngles(LLegX, LLegY, LLegZ),
                new EulerAngles(RLegX, RLegY, RLegZ));
        }

        /// <summary>把一份姿态（撤销/重做回填）摊回十八个轴与 PreviewPose，不触发反向同步。</summary>
        public void Apply(PoseState pose)
        {
            syncing = true;
            try
            {
                HeadX = (float)pose.Head.X;
                HeadY = (float)pose.Head.Y;
                HeadZ = (float)pose.Head.Z;
                BodyX = (float)pose.Body.X;
                BodyY = (float)pose.Body.Y;
                BodyZ = (float)pose.Body.Z;
                LArmX = (float)pose.LeftArm.X;
                LArmY = (float)pose.LeftArm.Y;
                LArmZ = (float)pose.LeftArm.Z;
                RArmX = (float)pose.RightArm.X;
                RArmY = (float)pose.RightArm.Y;
                RArmZ = (float)pose.RightArm.Z;
                LLegX = (float)pose.LeftLeg.X;
                LLegY = (float)pose.LeftLeg.Y;
                LLegZ = (float)pose.LeftLeg.Z;
                RLegX = (float)pose.RightLeg.X;
                RLegY = (float)pose.RightLeg.Y;
                RLegZ = (float)pose.RightLeg.Z;
                PreviewPose = pose;
            }
            finally
            {
                syncing = false;
            }
        }
        #endregion

        /// <summary>
        /// 姿态的十八根轴。姿态同步、一次编辑的合并键、撤销的覆盖范围都问这一份名单。
        /// </summary>
        public static readonly HashSet<string> PoseAxisNames =
        [
            "HeadX", "HeadY", "HeadZ",
            "BodyX", "BodyY", "BodyZ",
            "LArmX", "LArmY", "LArmZ",
            "RArmX", "RArmY", "RArmZ",
            "LLegX", "LLegY", "LLegZ",
            "RLegX", "RLegY", "RLegZ",
        ];

        #region 方法
        /// <summary>
        /// 合并键取到"部位"这一级。三轴合一控件一次拖动会同时改 X 与 Y（三块 TextBlock 的 Tag 各绑一根轴），
        /// 按轴分组会把一次拖动拆成好几步；单根滑块也落在这个窗口里，照样只算一步。
        /// </summary>
        public static string PartKeyOf(string axisName) => axisName[..^1];

        protected override void OnPropertyChanged(PropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.PropertyName is null)
            {
                return;
            }
            if (syncing)
            {
                return;
            }
            if (PoseAxisNames.Contains(e.PropertyName))
            {
                // 轴动了：重算 PreviewPose（视口拖拽与界面滑块共用的那一份）。
                PreviewPose = BuildPose();
            }
        }
        #endregion
    }
}
