namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 六个部位各自的姿态，对应 NBT 的 <c>Pose</c>。
    /// 六个部位写成显式属性而不是字典：少一个部位在编译期就该报错，
    /// 而不是等到输出命令时才发现少了一段。
    /// </summary>
    public sealed record PoseState(
        EulerAngles Head,
        EulerAngles Body,
        EulerAngles LeftArm,
        EulerAngles RightArm,
        EulerAngles LeftLeg,
        EulerAngles RightLeg)
    {
        #region Property
        public static PoseState Default { get; } = new(
            EulerAngles.Zero,
            EulerAngles.Zero,
            EulerAngles.Zero,
            EulerAngles.Zero,
            EulerAngles.Zero,
            EulerAngles.Zero);

        public bool IsDefault => this == Default;

        public EulerAngles this[ArmorStandPart part]
        {
            get
            {
                return part switch
                {
                    ArmorStandPart.Head => Head,
                    ArmorStandPart.Body => Body,
                    ArmorStandPart.LeftArm => LeftArm,
                    ArmorStandPart.RightArm => RightArm,
                    ArmorStandPart.LeftLeg => LeftLeg,
                    ArmorStandPart.RightLeg => RightLeg,
                    _ => EulerAngles.Zero,
                };
            }
        }
        #endregion

        /// <summary>换掉某一个部位的姿态，其余五个原样保留。</summary>
        public PoseState With(ArmorStandPart part, EulerAngles angles)
        {
            return part switch
            {
                ArmorStandPart.Head => this with { Head = angles },
                ArmorStandPart.Body => this with { Body = angles },
                ArmorStandPart.LeftArm => this with { LeftArm = angles },
                ArmorStandPart.RightArm => this with { RightArm = angles },
                ArmorStandPart.LeftLeg => this with { LeftLeg = angles },
                ArmorStandPart.RightLeg => this with { RightLeg = angles },
                _ => this,
            };
        }
    }
}
