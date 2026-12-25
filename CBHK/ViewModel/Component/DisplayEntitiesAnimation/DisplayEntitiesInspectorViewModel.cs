using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Editing;
using CBHK.Utility.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media.Media3D;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation
{
    /// <summary>
    /// 右侧检查器：只读当前选中节点，按 display.mcdoc 的 DisplayBase 与 BlockDisplay 字段生成滑块与数字框。
    /// 编辑统一走活动页签的 <see cref="DisplayEntitiesSceneSession"/>：滑块拖拽与数字框输入合并为一步撤销，其余修改每次各记一步。
    /// </summary>
    public sealed partial class DisplayEntitiesInspectorViewModel : ObservableObject
    {
        private const string ContinuousEditLabel = "编辑节点属性";
        private readonly DisplayEntitiesSceneEditor scene;
        private DisplayEntitiesAnimationNode boundNode;
        private DisplayEntitiesSceneSession subscribedSession;
        private DisplayEntitiesSceneSession editSession;
        private bool editActive;

        public DisplayEntitiesInspectorViewModel(DisplayEntitiesSceneEditor scene)
        {
            this.scene = scene ?? throw new ArgumentNullException(nameof(scene));
            this.scene.PropertyChanged += Scene_PropertyChanged;
            Rebuild();
        }

        /// <summary>display.transformation：平移、左旋转（欧拉角，度）、缩放、右旋转（四元数分量）。</summary>
        public ObservableCollection<DisplayEntitiesInspectorField> TransformFields { get; } = new ObservableCollection<DisplayEntitiesInspectorField>();

        /// <summary>DisplayBase 的其余数值字段：阴影、插值、可见范围、包围盒、亮度、发光颜色。</summary>
        public ObservableCollection<DisplayEntitiesInspectorField> DisplayFields { get; } = new ObservableCollection<DisplayEntitiesInspectorField>();

        [ObservableProperty]
        private string selectedNodeHeader = string.Empty;

        [ObservableProperty]
        private bool showNodeHeader;

        [ObservableProperty]
        private bool showEmptyMessage = true;

        [ObservableProperty]
        private string emptyMessage = string.Empty;

        [ObservableProperty]
        private bool showTransformSection;

        [ObservableProperty]
        private bool showDisplaySection;

        [ObservableProperty]
        private bool showBlockSection;

        [ObservableProperty]
        private string selectedBillboard = "fixed";

        [ObservableProperty]
        private string blockStateName = string.Empty;

        [ObservableProperty]
        private string blockStateSummary = string.Empty;

        public bool IsBillboardFixed
        {
            get { return string.Equals(SelectedBillboard, "fixed", StringComparison.Ordinal); }
        }

        public bool IsBillboardVertical
        {
            get { return string.Equals(SelectedBillboard, "vertical", StringComparison.Ordinal); }
        }

        public bool IsBillboardHorizontal
        {
            get { return string.Equals(SelectedBillboard, "horizontal", StringComparison.Ordinal); }
        }

        public bool IsBillboardCenter
        {
            get { return string.Equals(SelectedBillboard, "center", StringComparison.Ordinal); }
        }

        partial void OnSelectedBillboardChanged(string value)
        {
            OnPropertyChanged(nameof(IsBillboardFixed));
            OnPropertyChanged(nameof(IsBillboardVertical));
            OnPropertyChanged(nameof(IsBillboardHorizontal));
            OnPropertyChanged(nameof(IsBillboardCenter));
        }

        partial void OnBlockStateNameChanged(string value)
        {
            DisplayEntitiesAnimationNode node = boundNode;
            if (node is null || node.Kind != DisplayEntitiesAnimationNodeKind.BlockDisplayer)
            {
                return;
            }
            string next = (value ?? string.Empty).Trim();
            string current = node.Display?.BlockStateName ?? string.Empty;
            if (string.Equals(current, next, StringComparison.Ordinal))
            {
                return;
            }
            ApplyEdit("编辑方块状态", delegate
            {
                node.Display.BlockStateName = next;
                node.NotifyEdited();
            });
            RefreshValues();
        }

        /// <summary>开始连续编辑（滑块拖拽或数字框输入聚焦时调用）：之后的字段写入合并进同一事务。</summary>
        public void BeginContinuousEdit()
        {
            if (editActive)
            {
                return;
            }
            DisplayEntitiesSceneSession session = scene.ActiveSession;
            if (session is null || boundNode is null)
            {
                return;
            }
            editSession = session;
            editActive = true;
            session.BeginTransaction(ContinuousEditLabel);
        }

        /// <summary>结束连续编辑（滑块拖拽结束或数字框失焦时调用）：提交为一步撤销并刷新字段显示。</summary>
        public void CommitContinuousEdit()
        {
            if (!editActive)
            {
                return;
            }
            editActive = false;
            DisplayEntitiesSceneSession session = editSession;
            editSession = null;
            if (session is not null && session.IsInTransaction)
            {
                session.CommitTransaction();
            }
            RefreshValues();
        }

        [RelayCommand]
        private void SetBillboard(string value)
        {
            DisplayEntitiesAnimationNode node = boundNode;
            if (node is null || !IsDisplayKind(node.Kind) || string.IsNullOrEmpty(value))
            {
                return;
            }
            string current = string.IsNullOrEmpty(node.Display.Billboard) ? "fixed" : node.Display.Billboard;
            if (string.Equals(current, value, StringComparison.Ordinal))
            {
                // 绑定为 OneWay：按钮自身已先行切换 IsChecked，这里重新通知把勾选状态拉回当前值。
                OnPropertyChanged(nameof(IsBillboardFixed));
                OnPropertyChanged(nameof(IsBillboardVertical));
                OnPropertyChanged(nameof(IsBillboardHorizontal));
                OnPropertyChanged(nameof(IsBillboardCenter));
                return;
            }
            ApplyEdit("编辑 billboard", delegate
            {
                node.Display.Billboard = value;
                node.NotifyEdited();
            });
            RefreshValues();
        }

        private void Scene_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(e.PropertyName)
                || e.PropertyName == nameof(DisplayEntitiesSceneEditor.SelectedNode)
                || e.PropertyName == nameof(DisplayEntitiesSceneEditor.HasActiveScene)
                || e.PropertyName == nameof(DisplayEntitiesSceneEditor.SceneNodes))
            {
                Rebuild();
                return;
            }
            RefreshValues();
        }

        private void Rebuild()
        {
            CommitContinuousEdit();
            UnsubscribeSession();
            boundNode = scene.SelectedNode;
            DisplayEntitiesSceneSession session = scene.ActiveSession;
            if (session is not null)
            {
                subscribedSession = session;
                session.Changed += Session_Changed;
                session.Restored += Session_Restored;
            }
            TransformFields.Clear();
            DisplayFields.Clear();
            DisplayEntitiesAnimationNode node = boundNode;
            bool editable = node is not null && IsDisplayKind(node.Kind);
            ShowNodeHeader = node is not null;
            SelectedNodeHeader = node is null ? string.Empty : node.Name + " · " + node.KindLabel;
            if (!editable)
            {
                ShowEmptyMessage = true;
                EmptyMessage = node is null
                    ? "在左侧场景树或预览视口中选择一个展示实体节点以编辑属性"
                    : "此节点类型没有可编辑的展示实体属性";
                ShowTransformSection = false;
                ShowDisplaySection = false;
                ShowBlockSection = false;
                SelectedBillboard = "fixed";
                BlockStateName = string.Empty;
                BlockStateSummary = string.Empty;
                return;
            }
            ShowEmptyMessage = false;
            EmptyMessage = string.Empty;
            BuildTransformFields(node);
            BuildDisplayFields(node);
            ShowTransformSection = TransformFields.Count > 0;
            ShowDisplaySection = DisplayFields.Count > 0;
            ShowBlockSection = node.Kind == DisplayEntitiesAnimationNodeKind.BlockDisplayer;
            RefreshValues();
        }

        private void UnsubscribeSession()
        {
            if (subscribedSession is null)
            {
                return;
            }
            subscribedSession.Changed -= Session_Changed;
            subscribedSession.Restored -= Session_Restored;
            subscribedSession = null;
        }

        private void Session_Changed(object sender, EventArgs e)
        {
            RefreshValues();
        }

        private void Session_Restored(object sender, EventArgs e)
        {
            Rebuild();
        }

        private void ApplyEdit(string label, Action mutate)
        {
            DisplayEntitiesSceneSession session = scene.ActiveSession;
            if (session is null || mutate is null)
            {
                return;
            }
            if (editActive && ReferenceEquals(session, editSession))
            {
                mutate();
                return;
            }
            if (editActive)
            {
                CommitContinuousEdit();
                session = scene.ActiveSession;
                if (session is null)
                {
                    return;
                }
            }
            session.RecordDiscreteEdit(label, mutate);
        }

        private void RefreshValues()
        {
            DisplayEntitiesAnimationNode node = boundNode;
            if (node is null)
            {
                return;
            }
            SelectedNodeHeader = node.Name + " · " + node.KindLabel;
            foreach (DisplayEntitiesInspectorField field in TransformFields)
            {
                field.Refresh();
            }
            foreach (DisplayEntitiesInspectorField field in DisplayFields)
            {
                field.Refresh();
            }
            DisplayEntitiesDisplayData display = node.Display;
            string billboard = display?.Billboard;
            SelectedBillboard = string.IsNullOrEmpty(billboard) ? "fixed" : billboard;
            string blockName = display?.BlockStateName ?? string.Empty;
            if (!string.Equals(BlockStateName, blockName, StringComparison.Ordinal))
            {
                BlockStateName = blockName;
            }
            BlockStateSummary = BuildBlockStateSummary(display);
        }

        private void BuildTransformFields(DisplayEntitiesAnimationNode node)
        {
            AddField(TransformFields, "平移 X", -16, 16, 4, false, delegate { return node.Transform.Translation.X; }, delegate (double value) { node.Transform = node.Transform with { Translation = ReplaceVector(node.Transform.Translation, value, null, null) }; });
            AddField(TransformFields, "平移 Y", -16, 16, 4, false, delegate { return node.Transform.Translation.Y; }, delegate (double value) { node.Transform = node.Transform with { Translation = ReplaceVector(node.Transform.Translation, null, value, null) }; });
            AddField(TransformFields, "平移 Z", -16, 16, 4, false, delegate { return node.Transform.Translation.Z; }, delegate (double value) { node.Transform = node.Transform with { Translation = ReplaceVector(node.Transform.Translation, null, null, value) }; });
            AddField(TransformFields, "左旋 X", -180, 180, 2, false, delegate { return node.Transform.GetLeftEulerDegrees().X; }, delegate (double value) { EulerDegrees euler = node.Transform.GetLeftEulerDegrees(); node.Transform = node.Transform.WithLeftEuler(new EulerDegrees(value, euler.Y, euler.Z)); });
            AddField(TransformFields, "左旋 Y", -180, 180, 2, false, delegate { return node.Transform.GetLeftEulerDegrees().Y; }, delegate (double value) { EulerDegrees euler = node.Transform.GetLeftEulerDegrees(); node.Transform = node.Transform.WithLeftEuler(new EulerDegrees(euler.X, value, euler.Z)); });
            AddField(TransformFields, "左旋 Z", -180, 180, 2, false, delegate { return node.Transform.GetLeftEulerDegrees().Z; }, delegate (double value) { EulerDegrees euler = node.Transform.GetLeftEulerDegrees(); node.Transform = node.Transform.WithLeftEuler(new EulerDegrees(euler.X, euler.Y, value)); });
            AddField(TransformFields, "缩放 X", -8, 8, 4, false, delegate { return node.Transform.Scale.X; }, delegate (double value) { node.Transform = node.Transform with { Scale = ReplaceVector(node.Transform.Scale, value, null, null) }; });
            AddField(TransformFields, "缩放 Y", -8, 8, 4, false, delegate { return node.Transform.Scale.Y; }, delegate (double value) { node.Transform = node.Transform with { Scale = ReplaceVector(node.Transform.Scale, null, value, null) }; });
            AddField(TransformFields, "缩放 Z", -8, 8, 4, false, delegate { return node.Transform.Scale.Z; }, delegate (double value) { node.Transform = node.Transform with { Scale = ReplaceVector(node.Transform.Scale, null, null, value) }; });
            AddField(TransformFields, "右旋 X", -1, 1, 4, false, delegate { return node.Transform.RightRotation.X; }, delegate (double value) { ApplyRightRotationComponent(node, 0, value); });
            AddField(TransformFields, "右旋 Y", -1, 1, 4, false, delegate { return node.Transform.RightRotation.Y; }, delegate (double value) { ApplyRightRotationComponent(node, 1, value); });
            AddField(TransformFields, "右旋 Z", -1, 1, 4, false, delegate { return node.Transform.RightRotation.Z; }, delegate (double value) { ApplyRightRotationComponent(node, 2, value); });
            AddField(TransformFields, "右旋 W", -1, 1, 4, false, delegate { return node.Transform.RightRotation.W; }, delegate (double value) { ApplyRightRotationComponent(node, 3, value); });
        }

        private void BuildDisplayFields(DisplayEntitiesAnimationNode node)
        {
            AddField(DisplayFields, "阴影半径", 0, 8, 3, true, delegate { return node.Display.ShadowRadius ?? 0; }, delegate (double value) { node.Display.ShadowRadius = value; node.NotifyEdited(); });
            AddField(DisplayFields, "阴影强度", 0, 1, 3, true, delegate { return node.Display.ShadowStrength ?? 1; }, delegate (double value) { node.Display.ShadowStrength = value; node.NotifyEdited(); });
            AddField(DisplayFields, "起始插值", -20, 20, 0, false, delegate { return node.Display.StartInterpolation ?? 0; }, delegate (double value) { node.Display.StartInterpolation = (int)Math.Round(value); node.NotifyEdited(); });
            AddField(DisplayFields, "插值时长", 0, 100, 0, true, delegate { return node.Display.InterpolationDuration ?? 0; }, delegate (double value) { node.Display.InterpolationDuration = (int)Math.Round(value); node.NotifyEdited(); });
            AddField(DisplayFields, "传送时长", 0, 59, 0, true, delegate { return node.Display.TeleportDuration ?? 0; }, delegate (double value) { node.Display.TeleportDuration = (int)Math.Round(value); node.NotifyEdited(); });
            AddField(DisplayFields, "可见范围", 0, 8, 2, true, delegate { return node.Display.ViewRange ?? 1; }, delegate (double value) { node.Display.ViewRange = value; node.NotifyEdited(); });
            AddField(DisplayFields, "宽度", 0, 8, 2, true, delegate { return node.Display.Width ?? 0; }, delegate (double value) { node.Display.Width = value; node.NotifyEdited(); });
            AddField(DisplayFields, "高度", 0, 8, 2, true, delegate { return node.Display.Height ?? 0; }, delegate (double value) { node.Display.Height = value; node.NotifyEdited(); });
            AddField(DisplayFields, "天空亮度", 0, 15, 0, true, delegate { return node.Display.BrightnessSky ?? 0; }, delegate (double value) { node.Display.BrightnessSky = (int)Math.Round(value); node.NotifyEdited(); });
            AddField(DisplayFields, "方块亮度", 0, 15, 0, true, delegate { return node.Display.BrightnessBlock ?? 0; }, delegate (double value) { node.Display.BrightnessBlock = (int)Math.Round(value); node.NotifyEdited(); });
            AddField(DisplayFields, "发光颜色", 0, 16777215, 0, true, delegate { return node.Display.GlowColorOverride ?? 0; }, delegate (double value) { node.Display.GlowColorOverride = (int)Math.Round(value); node.NotifyEdited(); });
        }

        private void AddField(ObservableCollection<DisplayEntitiesInspectorField> target, string label, double minimum, double maximum, int decimals, bool clampToRange, Func<double> read, Action<double> write)
        {
            target.Add(new DisplayEntitiesInspectorField(label, minimum, maximum, decimals, clampToRange, read, write, ApplyEdit));
        }

        private static void ApplyRightRotationComponent(DisplayEntitiesAnimationNode node, int component, double value)
        {
            Quaternion current = node.Transform.RightRotation;
            Quaternion candidate;
            if (component == 0)
            {
                candidate = new Quaternion(value, current.Y, current.Z, current.W);
            }
            else if (component == 1)
            {
                candidate = new Quaternion(current.X, value, current.Z, current.W);
            }
            else if (component == 2)
            {
                candidate = new Quaternion(current.X, current.Y, value, current.W);
            }
            else
            {
                candidate = new Quaternion(current.X, current.Y, current.Z, value);
            }
            Quaternion normalized;
            if (!DisplayEntitiesTransform.TryNormalize(candidate, out normalized))
            {
                throw new InvalidOperationException("四元数长度不能为零");
            }
            node.Transform = node.Transform with { RightRotation = normalized };
        }

        private static Vector3D ReplaceVector(Vector3D value, double? x, double? y, double? z)
        {
            return new Vector3D(x ?? value.X, y ?? value.Y, z ?? value.Z);
        }

        private static bool IsDisplayKind(DisplayEntitiesAnimationNodeKind kind)
        {
            return kind == DisplayEntitiesAnimationNodeKind.BlockDisplayer
                || kind == DisplayEntitiesAnimationNodeKind.ItemDisplayer
                || kind == DisplayEntitiesAnimationNodeKind.TextDisplayer;
        }

        private static string BuildBlockStateSummary(DisplayEntitiesDisplayData display)
        {
            if (display is null || display.BlockStateProperties.Count == 0)
            {
                return "方块属性：无";
            }
            List<string> pairs = new List<string>();
            foreach (KeyValuePair<string, string> pair in display.BlockStateProperties)
            {
                pairs.Add(pair.Key + "=" + pair.Value);
            }
            return "方块属性：" + string.Join("，", pairs);
        }
    }
}
