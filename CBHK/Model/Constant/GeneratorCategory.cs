using System;
using System.ComponentModel;

namespace CBHK.Model.Constant
{
    /// <summary>
    /// 主页分类按钮对应的功能/产出类别，枚举名就是按钮的稳定 Id（按钮文本只用于显示）。
    /// 位标志：一个入口可以同时属于多个类别，过滤时按位相与判断，命中的任一类都会列出它。
    /// </summary>
    [Flags]
    public enum GeneratorCategory
    {
        None = 0,
        [Description("实体")]
        Entity = 1 << 0,
        [Description("物品")]
        Item = 1 << 1,
        [Description("资源")]
        Resource = 1 << 2,
        [Description("世界")]
        World = 1 << 3,
        [Description("数据包")]
        Datapack = 1 << 4,
        [Description("命令")]
        Command = 1 << 5,
        [Description("Json文件")]
        JsonFile = 1 << 6,
        [Description("NBT文件")]
        NbtFile = 1 << 7,
    }
}
