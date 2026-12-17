using CBHK.CustomControl.Input;
using CBHK.Model.Data;
using MathNet.Numerics.Interpolation;

namespace CBHK.Interface.Data
{
    public interface IKeyFrameData
    {
        #region Property
        IInterpolation RightInterpolation  { get; set; }
        KeyFrameValueType RightValueType { get; set; }
        InterpolationType RightEasing { get; set; }
        object RightDeltaValue { get; set; }
        object RightValue { get; set; }
        object LeftValue { get; set; }
        #endregion
        IKeyFrameData Clone();
    }
}