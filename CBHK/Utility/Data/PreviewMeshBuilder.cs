using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 轻量的 WPF 网格构建器，取代原先来自 HelixToolkit.Wpf 的 MeshBuilder。
    /// 生成的仍是 WPF <see cref="MeshGeometry3D"/>（烟花预览与盔甲几何数据继续沿用），
    /// 盔甲预览在渲染前再转换成 SharpDX 的网格类型。
    /// </summary>
    public sealed class PreviewMeshBuilder
    {
        private readonly Point3DCollection positions = new();
        private readonly Vector3DCollection normals = new();
        private readonly PointCollection textureCoordinates = new();
        private readonly Int32Collection triangleIndices = new();

        public void AddQuad(Point3D p0, Point3D p1, Point3D p2, Point3D p3, Point uv0, Point uv1, Point uv2, Point uv3)
        {
            Vector3D normal = FaceNormal(p0, p1, p2);
            int baseIndex = positions.Count;
            AddVertex(p0, uv0, normal);
            AddVertex(p1, uv1, normal);
            AddVertex(p2, uv2, normal);
            AddVertex(p3, uv3, normal);
            triangleIndices.Add(baseIndex);
            triangleIndices.Add(baseIndex + 1);
            triangleIndices.Add(baseIndex + 2);
            triangleIndices.Add(baseIndex);
            triangleIndices.Add(baseIndex + 2);
            triangleIndices.Add(baseIndex + 3);
        }

        public void AddTriangle(Point3D p0, Point3D p1, Point3D p2, Point uv0, Point uv1, Point uv2)
        {
            Vector3D normal = FaceNormal(p0, p1, p2);
            int baseIndex = positions.Count;
            AddVertex(p0, uv0, normal);
            AddVertex(p1, uv1, normal);
            AddVertex(p2, uv2, normal);
            triangleIndices.Add(baseIndex);
            triangleIndices.Add(baseIndex + 1);
            triangleIndices.Add(baseIndex + 2);
        }

        /// <summary>沿路径扫出圆管（旋转环的圆环体用）：闭合路径首尾相接，截面边数由 sides 指定。</summary>
        public void AddTube(IList<Point3D> spine, double diameter, int sides, bool isTubeClosed, bool frontCap, bool backCap)
        {
            if (spine is null || spine.Count < 2)
            {
                return;
            }
            int count = spine.Count;
            int sideCount = Math.Max(3, sides);
            double radius = diameter * 0.5;
            if (radius <= 0)
            {
                return;
            }
            Vector3D[] tangents = new Vector3D[count];
            for (int i = 0; i < count; i++)
            {
                Point3D previous = isTubeClosed ? spine[(i - 1 + count) % count] : spine[Math.Max(0, i - 1)];
                Point3D next = isTubeClosed ? spine[(i + 1) % count] : spine[Math.Min(count - 1, i + 1)];
                Vector3D tangent = next - previous;
                if (tangent.LengthSquared < 1e-20)
                {
                    tangent = new Vector3D(1, 0, 0);
                }
                tangent.Normalize();
                tangents[i] = tangent;
            }
            int baseIndex = positions.Count;
            Vector3D frameNormal = Perpendicular(tangents[0]);
            for (int i = 0; i < count; i++)
            {
                Vector3D tangent = tangents[i];
                if (i > 0)
                {
                    Vector3D projected = frameNormal - tangent * Vector3D.DotProduct(frameNormal, tangent);
                    if (projected.LengthSquared < 1e-12)
                    {
                        projected = Perpendicular(tangent);
                    }
                    projected.Normalize();
                    frameNormal = projected;
                }
                Vector3D binormal = Vector3D.CrossProduct(tangent, frameNormal);
                binormal.Normalize();
                for (int j = 0; j < sideCount; j++)
                {
                    double angle = 2.0 * Math.PI * j / sideCount;
                    Vector3D offset = radius * (Math.Cos(angle) * frameNormal + Math.Sin(angle) * binormal);
                    Vector3D normal = offset;
                    normal.Normalize();
                    AddVertex(spine[i] + offset, new Point((double)j / sideCount, (double)i / count), normal);
                }
            }
            int segments = isTubeClosed ? count : count - 1;
            for (int i = 0; i < segments; i++)
            {
                int nextRow = (i + 1) % count;
                for (int j = 0; j < sideCount; j++)
                {
                    int nextSide = (j + 1) % sideCount;
                    int a = baseIndex + i * sideCount + j;
                    int b = baseIndex + i * sideCount + nextSide;
                    int c = baseIndex + nextRow * sideCount + nextSide;
                    int d = baseIndex + nextRow * sideCount + j;
                    triangleIndices.Add(a);
                    triangleIndices.Add(b);
                    triangleIndices.Add(c);
                    triangleIndices.Add(a);
                    triangleIndices.Add(c);
                    triangleIndices.Add(d);
                }
            }
            if (frontCap && !isTubeClosed)
            {
                AddCap(baseIndex, sideCount, spine[0], -tangents[0], radius, frameNormal, tangents[0]);
            }
            if (backCap && !isTubeClosed)
            {
                int lastRow = baseIndex + (count - 1) * sideCount;
                AddCap(lastRow, sideCount, spine[count - 1], tangents[count - 1], radius, frameNormal, tangents[count - 1]);
            }
        }

        private void AddCap(int ringStart, int sideCount, Point3D center, Vector3D normal, double radius, Vector3D frameNormal, Vector3D tangent)
        {
            Vector3D binormal = Vector3D.CrossProduct(tangent, frameNormal);
            binormal.Normalize();
            int centerIndex = positions.Count;
            AddVertex(center, new Point(0.5, 0.5), normal);
            int fanStart = positions.Count;
            for (int j = 0; j < sideCount; j++)
            {
                double angle = 2.0 * Math.PI * j / sideCount;
                Vector3D offset = radius * (Math.Cos(angle) * frameNormal + Math.Sin(angle) * binormal);
                AddVertex(center + offset, new Point(0.5 + 0.5 * Math.Cos(angle), 0.5 + 0.5 * Math.Sin(angle)), normal);
            }
            for (int j = 0; j < sideCount; j++)
            {
                int next = (j + 1) % sideCount;
                triangleIndices.Add(centerIndex);
                triangleIndices.Add(fanStart + j);
                triangleIndices.Add(fanStart + next);
            }
        }

        private static Vector3D Perpendicular(Vector3D tangent)
        {
            Vector3D reference = Math.Abs(tangent.X) < 0.9 ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0);
            Vector3D result = Vector3D.CrossProduct(tangent, reference);
            result.Normalize();
            return result;
        }

        private static Vector3D FaceNormal(Point3D p0, Point3D p1, Point3D p2)
        {
            Vector3D normal = Vector3D.CrossProduct(p1 - p0, p2 - p0);
            if (normal.LengthSquared < 1e-20)
            {
                return new Vector3D(0, 1, 0);
            }
            normal.Normalize();
            return normal;
        }

        private void AddVertex(Point3D position, Point uv, Vector3D normal)
        {
            positions.Add(position);
            textureCoordinates.Add(uv);
            normals.Add(normal);
        }

        public MeshGeometry3D ToMesh(bool generateNormals)
        {
            MeshGeometry3D mesh = new();
            mesh.Positions = positions;
            mesh.TextureCoordinates = textureCoordinates;
            mesh.TriangleIndices = triangleIndices;
            if (generateNormals)
            {
                mesh.Normals = normals;
            }
            return mesh;
        }
    }
}
