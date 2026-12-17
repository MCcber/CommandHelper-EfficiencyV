using CBHK.CustomControl.Input;
using CBHK.ViewModel.Generator;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        public static int NumberControlGate()
        {
            Checks checks = new();
            ArmorStandPoseEditor editor = new() { HeadX = -30, HeadY = 7, HeadZ = 3.25f };

            VectorNumbericUpDown textControl = new() { WaterMarkerText = "头" };
            BindingOperations.SetBinding(textControl, VectorNumbericUpDown.TextProperty,
                new Binding(nameof(ArmorStandPoseEditor.HeadX)) { Source = editor, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            checks.That(textControl.Text == "-30", "外部 Text 绑定只显示纯数值", "Text=" + textControl.Text);
            checks.That(textControl.Value == -30m, "Text 绑定同步内部 Value", "Value=" + textControl.Value);
            checks.That(textControl.DisplayText == "头:-30", "标签只在展示层拼接", "DisplayText=" + textControl.DisplayText);

            textControl.DisplayText = "45.5";
            VectorTextBox input = new() { Text = "45.5" };
            textControl.OnTextChanged(input, null);
            checks.That(editor.HeadX == 45.5f && textControl.Value == 45.5m, "输入写回文本绑定的数值源", "HeadX=" + editor.HeadX + " Value=" + textControl.Value);
            checks.That(textControl.Text == "45.5", "输入期间 Text 保持纯数值", "Text=" + textControl.Text);

            textControl.VectorNumbericUpDown_LostFocus(input, null);
            checks.That(textControl.Text == "45.5" && textControl.DisplayText == "头:45.5", "失焦只格式化展示层", "Text=" + textControl.Text + " Display=" + textControl.DisplayText);
            checks.That(editor.HeadX == 45.5f, "失焦不污染数值源", "HeadX=" + editor.HeadX);

            editor.HeadX = 12.5f;
            checks.That(textControl.Value == 12.5m && textControl.DisplayText == "头:12.5", "源更新同步值并带标签展示", "Value=" + textControl.Value + " Display=" + textControl.DisplayText);

            textControl.OnIncrease_Click(textControl, null);
            checks.That(textControl.Value == 13.5m && textControl.Text == "13.5" && editor.HeadX == 13.5f, "步进写回 Text 数值源", "Value=" + textControl.Value + " Text=" + textControl.Text + " HeadX=" + editor.HeadX);
            checks.That(textControl.DisplayText == "头:13.5", "步进后展示层仍带标签", "Display=" + textControl.DisplayText);

            VectorNumbericUpDown defaultMode = new();
            BindingOperations.SetBinding(defaultMode, VectorNumbericUpDown.TextProperty,
                new Binding(nameof(ArmorStandPoseEditor.HeadY)) { Source = editor, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            defaultMode.DisplayText = "9";
            defaultMode.OnTextChanged(new VectorTextBox { Text = "9" }, null);
            checks.That(editor.HeadY == 9f, "Text 绑定默认即双向", "HeadY=" + editor.HeadY);

            VectorNumbericUpDown valueControl = new() { WaterMarkerText = "值" };
            BindingOperations.SetBinding(valueControl, VectorNumbericUpDown.ValueProperty,
                new Binding(nameof(ArmorStandPoseEditor.HeadZ)) { Source = editor, Mode = BindingMode.TwoWay });
            checks.That(valueControl.Value == 3.25m && valueControl.Text == "3.25" && valueControl.DisplayText == "值:3.25", "Value 绑定初始化数值与展示", "Value=" + valueControl.Value + " Text=" + valueControl.Text + " Display=" + valueControl.DisplayText);
            valueControl.OnDecrease_Click(valueControl, null);
            checks.That(editor.HeadZ == 2.25f && valueControl.DisplayText == "值:2.25", "步进写回 Value 数值源", "HeadZ=" + editor.HeadZ + " Display=" + valueControl.DisplayText);

            return checks.Finish("--case number-control");
        }
    }
}
