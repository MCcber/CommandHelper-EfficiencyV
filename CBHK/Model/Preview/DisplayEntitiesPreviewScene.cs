using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Utility.Data;
using CBHK.Utility.Data.DisplayEntities;
using HelixToolkit.Wpf.SharpDX;
using DxGroupModel = HelixToolkit.Wpf.SharpDX.GroupModel3D;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;
using DxMeshModel = HelixToolkit.Wpf.SharpDX.MeshGeometryModel3D;
using DxPerspectiveCamera = HelixToolkit.Wpf.SharpDX.PerspectiveCamera;

namespace CBHK.Model.Preview;

/// <summary>
/// 展示实体场景的预览装配：把场景快照中的节点树映射成带层级世界矩阵的模型节点，
/// 方块/物品模型由 <see cref="DisplayEntitiesPreviewModelFactory"/> 经 geo 解析模块转换而来。
/// 拖动编辑时可通过 <see cref="UpdateNodeTransform"/> 只更新变换，不重建几何。
/// </summary>
public sealed class DisplayEntitiesPreviewScene : IPreviewScene
{
    private sealed class NodeEntry
    {
        public string Id;
        public string ParentId;
        public DisplayEntitiesNodeSnapshot Snapshot;
        public DisplayEntitiesTransform Local;
        public Matrix3D World;
        public DxGroupModel Group;
        public List<DxMeshModel> Models = [];
        public bool IsVisible = true;
        public DxMaterial BaseMaterial;
        public Rect3D LocalMeshBounds;
        public List<string> ChildIds = [];
    }

    private readonly DxGroupModel root = new();
    private readonly Dictionary<string, NodeEntry> entries = new(StringComparer.Ordinal);
    private readonly Dictionary<Element3D, string> modelToNode = new();
    private readonly string sceneDirectory;
    private Rect3D bounds = Rect3D.Empty;
    private bool renderOnTop;

    public DisplayEntitiesPreviewScene(DisplayEntitiesSceneSnapshot snapshot, string sceneDirectory)
    {
        this.sceneDirectory = sceneDirectory;
        if (snapshot?.Nodes is not null)
        {
            foreach (DisplayEntitiesNodeSnapshot node in snapshot.Nodes)
            {
                BuildNode(node, null, Matrix3D.Identity, ref bounds);
            }
        }
        LayoutChanged?.Invoke(this, EventArgs.Empty);
        OutlineChanged?.Invoke(this, EventArgs.Empty);
    }

    public DxGroupModel Root => root;

    public Rect3D Bounds => bounds;

    public bool RenderOnTop
    {
        get => renderOnTop;
        set
        {
            if (renderOnTop == value)
            {
                return;
            }
            renderOnTop = value;
            ApplyDepthBias();
            OutlineChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler LayoutChanged;

    public event EventHandler OutlineChanged;

    public DxMaterial BaseMaterial { get; private set; }

    public int VisualNodeCount
    {
        get
        {
            int count = 0;
            foreach (NodeEntry entry in entries.Values)
            {
                if (entry.Models.Count > 0)
                {
                    count++;
                }
            }
            return count;
        }
    }

    public int VisualMeshCount
    {
        get
        {
            int count = 0;
            foreach (NodeEntry entry in entries.Values)
            {
                count += entry.Models.Count;
            }
            return count;
        }
    }

    /// <summary>按节点 id 取当前快照（含 display/transform/pivot/model_source）。</summary>
    public DisplayEntitiesNodeSnapshot GetNodeSnapshot(string nodeId)
    {
        return !string.IsNullOrEmpty(nodeId) && entries.TryGetValue(nodeId, out NodeEntry entry) ? entry.Snapshot : null;
    }

    /// <summary>节点当前世界矩阵（局部→世界）；未知节点返回恒等矩阵。</summary>
    public Matrix3D GetNodeWorldMatrix(string nodeId)
    {
        return !string.IsNullOrEmpty(nodeId) && entries.TryGetValue(nodeId, out NodeEntry entry) ? entry.World : Matrix3D.Identity;
    }

    /// <summary>父节点世界矩阵；根级节点返回恒等矩阵。</summary>
    public Matrix3D GetParentWorldMatrix(string nodeId)
    {
        if (!string.IsNullOrEmpty(nodeId) && entries.TryGetValue(nodeId, out NodeEntry entry)
            && !string.IsNullOrEmpty(entry.ParentId) && entries.TryGetValue(entry.ParentId, out NodeEntry parent))
        {
            return parent.World;
        }
        return Matrix3D.Identity;
    }

    /// <summary>拖拽编辑中实时更新节点局部变换：只重算该节点及后代的世界矩阵并更新节点组变换，不重建几何。</summary>
    public void UpdateNodeTransform(string nodeId, DisplayEntitiesTransform transform)
    {
        if (string.IsNullOrEmpty(nodeId) || !entries.TryGetValue(nodeId, out NodeEntry entry))
        {
            return;
        }
        entry.Local = transform ?? DisplayEntitiesTransform.Identity;
        Matrix3D parentWorld = Matrix3D.Identity;
        if (!string.IsNullOrEmpty(entry.ParentId) && entries.TryGetValue(entry.ParentId, out NodeEntry parent))
        {
            parentWorld = parent.World;
        }
        UpdateWorld(entry, parentWorld);
        UpdateBounds();
        OutlineChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>命中测试拿到的元素换回节点 id；隐藏节点的模型返回 null。</summary>
    public string LocateNode(Element3D model)
    {
        if (model is null || !modelToNode.TryGetValue(model, out string id))
        {
            return null;
        }
        if (entries.TryGetValue(id, out NodeEntry entry) && !entry.IsVisible)
        {
            return null;
        }
        return id;
    }

    /// <summary>选中高亮：只替换可见节点的材质；null 恢复基础材质。</summary>
    public void SetNodeHighlight(string nodeId, DxMaterial highlight)
    {
        foreach (NodeEntry entry in entries.Values)
        {
            if (entry.Models.Count == 0 || !string.Equals(entry.Id, nodeId, StringComparison.Ordinal))
            {
                continue;
            }
            DxMaterial material = entry.IsVisible ? highlight ?? entry.BaseMaterial : null;
            foreach (DxMeshModel model in entry.Models)
            {
                model.Material = material;
            }
        }
        OutlineChanged?.Invoke(this, EventArgs.Empty);
    }

    public Geometry BuildOutline(DxPerspectiveCamera camera, double width, double height)
    {
        return null;
    }

    private void BuildNode(DisplayEntitiesNodeSnapshot node, string parentId, Matrix3D parentWorld, ref Rect3D union)
    {
        if (node is null)
        {
            return;
        }
        string id = string.IsNullOrEmpty(node.Id) ? Guid.NewGuid().ToString("N") : node.Id;
        DisplayEntitiesTransform local = node.Transform ?? DisplayEntitiesTransform.Identity;
        Matrix3D localMatrix = local.Compose();
        Matrix3D world = Matrix3D.Multiply(localMatrix, parentWorld);
        NodeEntry entry = new()
        {
            Id = id,
            ParentId = parentId,
            Snapshot = node,
            Local = local,
            World = world,
            IsVisible = node.IsVisible,
        };
        entries[id] = entry;
        if (!string.IsNullOrEmpty(parentId) && entries.TryGetValue(parentId, out NodeEntry parent))
        {
            parent.ChildIds.Add(id);
        }

        DisplayEntitiesPreviewModel model = DisplayEntitiesPreviewModelFactory.ForNode(node, sceneDirectory);
        if (model is not null && model.MeshSet is not null && model.Material is not null && !model.MeshSet.Bones.IsDefaultOrEmpty)
        {
            DxGroupModel group = new()
            {
                Transform = new MatrixTransform3D(world),
            };
            List<DxMeshModel> models = [];
            foreach (GeoBoneMesh bone in model.MeshSet.Bones)
            {
                if (bone is null || !bone.HasGeometry)
                {
                    continue;
                }
                DxMeshModel visual = bone.CreateSharpDxVisual(node.IsVisible ? model.Material : null);
                models.Add(visual);
                group.Children.Add(visual);
                modelToNode[visual] = id;
                if (node.IsVisible)
                {
                    ApplyDepthBias(visual, renderOnTop);
                }
            }
            if (models.Count > 0)
            {
                root.Children.Add(group);
                entry.Group = group;
                entry.Models = models;
                entry.BaseMaterial = model.Material;
                entry.LocalMeshBounds = model.MeshSet.Bounds;
                if (node.IsVisible)
                {
                    Rect3D nodeBounds = TransformBounds(model.MeshSet.Bounds, world);
                    if (!nodeBounds.IsEmpty)
                    {
                        union = union.IsEmpty ? nodeBounds : Rect3D.Union(union, nodeBounds);
                    }
                }
            }
        }

        if (node.Children is not null)
        {
            foreach (DisplayEntitiesNodeSnapshot child in node.Children)
            {
                BuildNode(child, id, world, ref union);
            }
        }
    }

    private void UpdateWorld(NodeEntry entry, Matrix3D parentWorld)
    {
        entry.World = Matrix3D.Multiply(entry.Local.Compose(), parentWorld);
        if (entry.Group is not null)
        {
            entry.Group.Transform = new MatrixTransform3D(entry.World);
        }
        foreach (string childId in entry.ChildIds)
        {
            if (entries.TryGetValue(childId, out NodeEntry child))
            {
                UpdateWorld(child, entry.World);
            }
        }
    }

    private void UpdateBounds()
    {
        Rect3D union = Rect3D.Empty;
        foreach (NodeEntry entry in entries.Values)
        {
            if (entry.Models.Count == 0 || !entry.IsVisible || entry.LocalMeshBounds.IsEmpty)
            {
                continue;
            }
            Rect3D nodeBounds = TransformBounds(entry.LocalMeshBounds, entry.World);
            if (!nodeBounds.IsEmpty)
            {
                union = union.IsEmpty ? nodeBounds : Rect3D.Union(union, nodeBounds);
            }
        }
        bounds = union;
    }

    private void ApplyDepthBias()
    {
        foreach (NodeEntry entry in entries.Values)
        {
            foreach (DxMeshModel model in entry.Models)
            {
                ApplyDepthBias(model, renderOnTop);
            }
        }
    }

    private static void ApplyDepthBias(Element3D element, bool top)
    {
        if (element is DxMeshModel model)
        {
            model.DepthBias = top ? PreviewAssembly.RenderOnTopDepthBias : 0;
        }
    }

    private static Rect3D TransformBounds(Rect3D local, Matrix3D matrix)
    {
        if (local.IsEmpty || double.IsNaN(local.X) || local.SizeX < 0 || local.SizeY < 0 || local.SizeZ < 0)
        {
            return Rect3D.Empty;
        }
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;
        for (int ix = 0; ix < 2; ix++)
        {
            for (int iy = 0; iy < 2; iy++)
            {
                for (int iz = 0; iz < 2; iz++)
                {
                    Point3D world = matrix.Transform(new Point3D(
                        local.X + ix * local.SizeX,
                        local.Y + iy * local.SizeY,
                        local.Z + iz * local.SizeZ));
                    minX = Math.Min(minX, world.X);
                    minY = Math.Min(minY, world.Y);
                    minZ = Math.Min(minZ, world.Z);
                    maxX = Math.Max(maxX, world.X);
                    maxY = Math.Max(maxY, world.Y);
                    maxZ = Math.Max(maxZ, world.Z);
                }
            }
        }
        return new Rect3D(minX, minY, minZ, maxX - minX, maxY - minY, maxZ - minZ);
    }
}
