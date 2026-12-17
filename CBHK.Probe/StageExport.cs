using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Media.Media3D;
using CBHK.Model.Preview;

namespace CBHK.Probe
{
    /// <summary>把小景的几何、UV、材质描述、灯光与取景相机导出成 JSON，供离线烘焙脚本使用。</summary>
    internal static class StageExport
    {
        #region 方法
        public static int Run(string outputPath)
        {
            WindowPerf.EnsureApplication();
            PreviewStage stage = PreviewStage.CreateDefault(out string note);
            CameraFrame camera = CameraOf(stage.Bounds, 620, 740);
            CameraFrame cameraHi = CameraOf(stage.Bounds, 1040, 1240);
            var payload = new
            {
                note,
                bounds = Rect(stage.Bounds),
                textures = stage.Textures,
                lights = stage.Lights.Select(light => new
                {
                    kind = light.Kind.ToString(),
                    position = Vec(light.Position),
                    color = new[] { (int)light.Color.R, (int)light.Color.G, (int)light.Color.B },
                    range = light.Range,
                    constantAttenuation = light.ConstantAttenuation,
                    linearAttenuation = light.LinearAttenuation,
                    quadraticAttenuation = light.QuadraticAttenuation,
                    bakePosition = Vec(light.BakePosition),
                }),
                camera = Camera(camera, 620, 740),
                cameraHi = Camera(cameraHi, 1040, 1240),
                faces = stage.Faces.Select(face => new
                {
                    p = new[] { Vec(face.P0), Vec(face.P1), Vec(face.P2), Vec(face.P3) },
                    uv = new[] { face.T0.X, face.T0.Y, face.T1.X, face.T1.Y, face.T2.X, face.T2.Y, face.T3.X, face.T3.Y },
                    paint = new
                    {
                        mode = face.Paint.Mode.ToString(),
                        texture = face.Paint.Texture,
                        u0 = face.Paint.U0,
                        v0 = face.Paint.V0,
                        u1 = face.Paint.U1,
                        v1 = face.Paint.V1,
                        color = new[] { (int)face.Paint.Color.R, (int)face.Paint.Color.G, (int)face.Paint.Color.B },
                        emissive = face.Paint.Emissive,
                        cutout = face.Paint.Cutout,
                        light = face.Paint.Light?.ToString(),
                    },
                }),
            };
            string path = string.IsNullOrWhiteSpace(outputPath)
                ? Path.Combine(Environment.CurrentDirectory, ".scratch", "bake", "stage.json")
                : outputPath;
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
            JsonSerializerOptions options = new() { WriteIndented = false };
            File.WriteAllText(path, JsonSerializer.Serialize(payload, options));
            Console.WriteLine("[信息] 小景导出=" + path + " 面=" + stage.Faces.Count + " 贴图=" + stage.Textures.Count + " 灯具=" + stage.Lights.Count + " 提示=" + note);
            return 0;
        }

        private static CameraFrame CameraOf(Rect3D bounds, double width, double height)
        {
            PerspectiveCamera camera = new();
            ModelCameraPresets.ApplyLens(camera, width, height);
            ModelCameraPresets.ForStage(bounds, width, height).ApplyTo(camera);
            return new CameraFrame(camera.Position, camera.LookDirection, camera.UpDirection, camera.FieldOfView, camera.NearPlaneDistance, camera.FarPlaneDistance);
        }

        private static object Camera(CameraFrame frame, double width, double height) => new
        {
            position = Vec(frame.Position),
            look = Vec(frame.LookDirection),
            up = Vec(frame.UpDirection),
            fov = frame.FieldOfView,
            near = frame.NearPlaneDistance,
            far = frame.FarPlaneDistance,
            width,
            height,
        };


        private static double[] Vec(Point3D point) => [point.X, point.Y, point.Z];

        private static double[] Vec(Vector3D vector) => [vector.X, vector.Y, vector.Z];

        private static double[] Rect(Rect3D rect) => [rect.X, rect.Y, rect.Z, rect.SizeX, rect.SizeY, rect.SizeZ];
        #endregion

        private sealed record CameraFrame(Point3D Position, Vector3D LookDirection, Vector3D UpDirection, double FieldOfView, double NearPlaneDistance, double FarPlaneDistance);
    }
}
