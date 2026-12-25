using CBHK.CustomControl.Container;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;

/// <summary>把文件菜单描述渲染为 VectorTextMenuItem / Separator，保留项目主题菜单样式。</summary>
public static class DisplayEntitiesFileMenuPresenter
{
    public static void Populate(
        VectorContextMenu menu,
        IReadOnlyList<DisplayEntitiesFileMenuItem> entries,
        Func<string, object> resourceResolver)
    {
        if (menu is null)
        {
            return;
        }
        menu.Items.Clear();
        AppendItems(menu.Items, entries, resourceResolver, isSubmenu: false);
    }

    private static void AppendItems(
        ItemCollection items,
        IReadOnlyList<DisplayEntitiesFileMenuItem> entries,
        Func<string, object> resourceResolver,
        bool isSubmenu)
    {
        if (entries is null)
        {
            return;
        }
        Style itemStyle = (ResolveResource(resourceResolver, isSubmenu ? "FileTreeSubmenuItemStyle" : "FileContextMenuItemStyle") as Style)
            ?? ResolveResource(resourceResolver, "VectorTextMenuItemStyle") as Style;
        Style separatorStyle = ResolveResource(resourceResolver, "SceneContextSeparatorStyle") as Style;
        foreach (DisplayEntitiesFileMenuItem entry in entries)
        {
            if (entry is null)
            {
                continue;
            }
            if (entry.IsSeparator)
            {
                Separator separator = new();
                if (separatorStyle is not null)
                {
                    separator.Style = separatorStyle;
                }
                items.Add(separator);
                continue;
            }
            VectorTextMenuItem menuItem = new()
            {
                Header = entry.Header,
                Command = entry.Command,
                CommandParameter = entry.CommandParameter,
                IsEnabled = entry.IsEnabled,
            };
            if (itemStyle is not null)
            {
                menuItem.Style = itemStyle;
            }
            if (!string.IsNullOrEmpty(entry.IconResourceKey)
                && ResolveResource(resourceResolver, entry.IconResourceKey) is Geometry geometry)
            {
                Path icon = new()
                {
                    Data = geometry,
                    Width = 14,
                    Height = 14,
                    Stretch = Stretch.Uniform,
                    SnapsToDevicePixels = true,
                };
                icon.SetResourceReference(Shape.FillProperty, "CommonForeground");
                menuItem.Icon = icon;
            }
            if (entry.Children is { Count: > 0 })
            {
                AppendItems(menuItem.Items, entry.Children, resourceResolver, isSubmenu: true);
            }
            items.Add(menuItem);
        }
    }

    private static object ResolveResource(Func<string, object> resolver, string key)
    {
        object value = resolver?.Invoke(key);
        if (value is null)
        {
            value = Application.Current?.TryFindResource(key);
        }
        return value;
    }
}
