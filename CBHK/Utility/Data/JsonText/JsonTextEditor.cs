// 派生自 AvalonEdit 的 TextEditor：生成器页面直接用它，就自带 JSON 感知编辑能力。
// 例：<jsonText:JsonTextEditor x:Name="Editor" />  或  editor.Reload(text);
using System;
using System.Collections.Specialized;
using System.Reflection;
using System.Windows;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using CBHK.Utility.Data.Mcdoc;

namespace CBHK.Utility.Data.JsonText
{
    public class JsonTextEditor : TextEditor
    {
        private JsonTextState state;

        public JsonTextEditor()
        {
            Document ??= new TextDocument();
            if (TextArea.LeftMargins is INotifyCollectionChanged margins)
            {
                margins.CollectionChanged += LeftMargins_CollectionChanged;
            }
        }

        /// <summary>
        /// 行号栏的主题样式里，光标是 <c>themes/RightArrow.cur</c> 这条内嵌资源；
        /// WPF 载入流式光标必须先落一份临时文件（Cursor.LoadFromStream → %TEMP%\WPF\*.tmp），
        /// 临时目录不可写时取样式这一步就抛异常，整个窗口的 XAML 解析随之失败。
        /// 行号栏由 AvalonEdit 自己创建，只能在它进可视树之前把主题样式键抹掉：
        /// 没有样式键就不会去找那张字典，那条光标也就不会被实例化。
        /// </summary>
        private static readonly DependencyProperty DefaultStyleKeyProperty = (DependencyProperty)typeof(FrameworkElement)
            .GetField("DefaultStyleKeyProperty", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
            ?.GetValue(null);

        private void LeftMargins_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (DefaultStyleKeyProperty is null || e.NewItems is null)
            {
                return;
            }

            foreach (UIElement margin in e.NewItems)
                if (margin is LineNumberMargin)
                {
                    margin.SetValue(DefaultStyleKeyProperty, null);
                }
        }

        /// <summary>当前文档的 JSON 状态（解析结果 + 锚点表）。</summary>
        public JsonTextState State => state ??= CreateState();

        /// <summary>状态层不认识控件：光标由编辑器注入，整篇回写后按节点映射放回去。</summary>
        private JsonTextState CreateState()
        {
            var created = new JsonTextState(Document ??= new TextDocument())
            {
                CaretOffsetProvider = () => CaretOffset,
                CaretOffsetRestorer = offset => CaretOffset = offset,
            };
            return created;
        }

        public McdocJsonValue Root => State.Root;

        /// <summary>
        /// 换一代文本：原地更新 State（换实例会让外部持有者继续写在旧代上），
        /// 文本落地与重解析在同一次调用里完成。
        /// </summary>
        public void Reload(string text) => State.Reload(text);

        #region Property
        /// <summary>物理整篇写回次数（诊断 / 门禁用）。</summary>
        public int WholeWriteCount => State.WholeWriteCount;

        /// <summary>定向写回次数（只替换真正变过的那一段）。</summary>
        public int SpliceCount => State.SpliceCount;
        #endregion

        #region 方法
        /// <summary>把模型这一代定向写回编辑器：只换真正变过的字符段，锚点与光标自动跟着走。</summary>
        public bool SpliceModelText(string text, System.Collections.Generic.IDictionary<McdocJsonValue, McdocJsonSpan> spans)
            => State.SpliceModelText(text, spans);

        /// <summary>只重排一个子树并只替换它自己那段文本（结构编辑的常规路径）。</summary>
        public bool SpliceSubtree(McdocJsonValue modelRoot, McdocJsonValue node, int indentSize = 2)
            => State.SpliceSubtree(modelRoot, node, indentSize);

        /// <summary>数组尾部追加了一条：只把这一条插进文本（不重排整个数组）。</summary>
        public bool SpliceItemInsert(McdocJsonValue modelRoot, McdocJsonValue container, int indentSize = 2)
            => State.SpliceItemInsert(modelRoot, container, indentSize);

        /// <summary>数组尾部删掉了一条：只把这一条连它前面的逗号抹掉。</summary>
        public bool SpliceItemDelete(McdocJsonValue modelRoot, McdocJsonValue container, McdocJsonValue removedItem,
            int indentSize = 2)
            => State.SpliceItemDelete(modelRoot, container, removedItem, indentSize);

        /// <summary>编辑器文本已不代表模型（根换支 / 被顶回）：写同步并把 State 的 Root 指向模型。</summary>
        public bool AdoptModel(McdocJsonValue root, string text, System.Collections.Generic.IDictionary<McdocJsonValue, McdocJsonSpan> spans)
            => State.AdoptModel(root, text, spans);

        /// <summary>按节点改值：只替换该节点的文本片段，其余内容与光标位置不受影响。</summary>
        public void ReplaceValue(McdocJsonValue node, McdocJsonValue newValue) => State.ReplaceValue(node, newValue);

        public void RemoveProperty(McdocJsonValue node) => State.RemoveProperty(node);

        public void Reformat(int indentSize = 2) => State.Reformat(indentSize);

        public TextAnchor CreateCaretAnchor(int offset) => State.CreateCaretAnchor(offset);
        #endregion
    }
}
