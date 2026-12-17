using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using CBHK.Model.Geo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// geo.json 解析器。
    /// <para>
    /// 三条原则：
    /// ① 不按 `format_version` 拒绝文件——文件写什么就解析什么，用户可以换成模组的模型；
    /// ② 认不出的字段不丢也不报错，原样留在 <see cref="GeoModel.Source"/> 里，并由解析报告点名；
    /// ③ 只有"结构上根本无法解析"（不是 JSON、没有几何）才算失败。
    /// </para>
    /// <para>
    /// 两种根形式都认：现代的 `minecraft:geometry`（数组或单个对象），以及 Bedrock 旧式的
    /// 顶层 `geometry.&lt;id&gt;` 字典。后者带"子几何:父几何"的继承写法与骨骼级 `inflate` / `reset`，
    /// 盔甲层的七个变体就是这样从一个骨架派生出来的——不认继承就只能显示裸骨架。
    /// </para>
    /// </summary>
    public static class GeoModelParser
    {
        private static readonly string[] RootKeys = ["format_version", "minecraft:geometry"];

        /// <summary>几何对象自己能写的键。旧式几何把 visible_bounds 与 texturewidth 直接写在几何上。</summary>
        private static readonly string[] GeometryKeys =
        [
            "description", "bones",
            "texturewidth", "textureheight",
            "visible_bounds_width", "visible_bounds_height", "visible_bounds_offset",
        ];

        /// <summary>认得出、但本程序不消费的字段：报出来，别让人以为它们生效了。</summary>
        private static readonly string[] NotConsumedKeys = ["animations", "particle_effects", "locators"];

        private static readonly string[] DescriptionKeys =
        [
            "identifier", "texture_width", "texture_height",
            "visible_bounds_width", "visible_bounds_height", "visible_bounds_offset",
        ];

        /// <summary>骨骼级 `inflate`、`neverRender` 与 `mirror` 消费掉了；`reset` 在合并继承时就已经用完。
        /// 骨骼的 `mirror` 是立方体默认值：立方体自己没写 `mirror` 时继承它（Blockbench 的 mirror_uv 约定）。</summary>
        private static readonly string[] BoneKeys = ["name", "parent", "pivot", "rotation", "cubes", "binding", "inflate", "neverRender", "reset", "mirror"];

        private static readonly string[] CubeKeys =
        [
            "origin", "size", "pivot", "rotation", "inflate", "mirror", "uv", "uv_size",
        ];

        private static readonly string[] FaceNames = ["north", "south", "east", "west", "up", "down"];

        private static readonly string[] FaceUvKeys = ["uv", "uv_size"];

        #region 对外入口

        /// <summary>解析失败的原因要能直接显示给人看，所以用 <see cref="FormatException"/> 而不是返回码。</summary>
        public static bool TryParse(string json, out GeoModel model, out string error)
        {
            model = null;
            if (!TryParseAll(json, out ImmutableArray<GeoModel> models, out error))
            {
                return false;
            }
            if (models.IsDefaultOrEmpty)
            {
                error = "模型源里没有几何";
                return false;
            }

            model = models[0];
            return true;
        }

        /// <summary>一个文件里的所有几何。盔甲层的七个变体同住一个文件，只取第一份是不够的。</summary>
        public static bool TryParseAll(string json, out ImmutableArray<GeoModel> models, out string error)
        {
            try
            {
                models = ParseAll(json);
                error = "";
                return true;
            }
            catch (Exception exception) when (exception is FormatException or InvalidCastException
                or OverflowException or ArgumentException)
            {
                models = ImmutableArray<GeoModel>.Empty;
                error = exception.Message;
                return false;
            }
        }

        /// <summary>取第一份几何（旧调用方的口径）。</summary>
        public static GeoModel Parse(string json)
        {
            ImmutableArray<GeoModel> models = ParseAll(json);
            if (models.IsDefaultOrEmpty)
            {
                throw new FormatException("模型源里没有几何");
            }

            return models[0];
        }

        #endregion

        private static ImmutableArray<GeoModel> ParseAll(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new FormatException("模型源是空的");
            }

            JObject root;
            try
            {
                root = JObject.Parse(json);
            }
            catch (JsonException exception)
            {
                throw new FormatException("模型源不是合法 JSON：" + exception.Message, exception);
            }

            List<string> ignored = [];
            List<string> diagnostics = [];
            Dictionary<string, JObject> definitions = new(StringComparer.Ordinal);
            List<string> identifiers = [];

            JToken modernRoot = root["minecraft:geometry"];
            if (modernRoot is not null)
            {
                CollectUnknown(root, RootKeys, "根", ignored);
                foreach ((string identifier, JObject geometry) in ReadModern(modernRoot, diagnostics))
                {
                    if (definitions.ContainsKey(identifier))
                    {
                        diagnostics.Add("几何标识「" + identifier + "」重复，后一个不参与继承解析");
                        continue;
                    }
                    definitions[identifier] = geometry;
                    identifiers.Add(identifier);
                }
            }
            else
            {
                CollectLegacyRootUnknown(root, ignored);
                foreach (JProperty property in root.Properties())
                {
                    if (!property.Name.StartsWith("geometry.", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (property.Value is not JObject geometry)
                    {
                        diagnostics.Add("几何「" + property.Name + "」不是对象，已跳过");
                        continue;
                    }
                    if (definitions.ContainsKey(property.Name))
                    {
                        diagnostics.Add("几何标识「" + property.Name + "」重复，后一个不参与继承解析");
                        continue;
                    }
                    definitions[property.Name] = geometry;
                    identifiers.Add(property.Name);
                }
            }

            if (definitions.Count == 0)
            {
                throw new FormatException("缺少 minecraft:geometry，也没有 geometry.* 定义");
            }

            Dictionary<string, JObject> effective = new(StringComparer.Ordinal);
            List<GeoModel> models = [];
            foreach (string identifier in identifiers)
            {
                JObject merged = Effective(identifier, definitions, effective, diagnostics, []);
                // 登记的键可能带 ":父几何" 的继承后缀，模型自己的标识只能是冒号前那段。
                SplitIdentifier(identifier, out string childName, out _);
                // Source 一律是整个文件的根对象：任何一条路径都能回查（继承前的定义也在里面）。
                models.Add(ReadGeometry(merged, childName, root, (string)root["format_version"] ?? "", ignored, diagnostics));
            }

            return [.. models];
        }

        /// <summary>现代根形式：数组里每个对象自带 description.identifier；没有名字就按序号编一个。</summary>
        private static IEnumerable<(string Identifier, JObject Geometry)> ReadModern(JToken token, List<string> diagnostics)
        {
            if (token is JArray array)
            {
                for (int index = 0; index < array.Count; index++)
                {
                    if (array[index] is not JObject geometry)
                    {
                        diagnostics.Add("minecraft:geometry[" + index + "] 不是对象，已跳过");
                        continue;
                    }
                    yield return ((string)geometry.SelectToken("description.identifier") ?? "geometry#" + (index + 1), geometry);
                }
                yield break;
            }

            if (token is JObject single)
            {
                yield return ((string)single.SelectToken("description.identifier") ?? "geometry#1", single);
                yield break;
            }

            diagnostics.Add("minecraft:geometry 既不是数组也不是对象，没有任何几何");
        }

        /// <summary>
        /// 解继承：先解父，再把子几何按"同名骨骼覆盖、其余追加"合上来。
        /// 子几何只需要写改了哪几根骨骼，`reset: true` 表示这根骨骼在这一层不显示。
        /// </summary>
        private static JObject Effective(string identifier, IReadOnlyDictionary<string, JObject> definitions,
            Dictionary<string, JObject> cache, List<string> diagnostics, List<string> path)
        {
            // 登记的键可能带 ":父几何"，缓存与查找一律按冒号前那段（真正的几何名）。
            SplitIdentifier(identifier, out string childName, out string parentName);
            if (cache.TryGetValue(childName, out JObject cached))
            {
                return (JObject)cached.DeepClone();
            }

            JObject own = Find(childName);

            JObject basis = new();
            if (!string.IsNullOrEmpty(parentName))
            {
                if (Find(parentName) is null)
                {
                    diagnostics.Add("几何「" + childName + "」的父「" + parentName + "」不存在，按无父处理");
                }
                else if (path.Contains(childName))
                {
                    diagnostics.Add("几何「" + childName + "」的继承链成环，环上按无父处理");
                }
                else
                {
                    path.Add(childName);
                    basis = Effective(parentName, definitions, cache, diagnostics, path);
                    path.RemoveAt(path.Count - 1);
                }
            }

            if (own is not null)
            {
                MergeDescription(basis, own);
                MergeBones(basis, own);
                foreach (JProperty property in own.Properties())
                {
                    if (property.Name is "bones" or "description")
                    {
                        continue;
                    }
                    basis[property.Name] = property.Value.DeepClone();
                }
            }

            cache[childName] = (JObject)basis.DeepClone();
            return basis;

            // 定义既可能按裸名登记，也可能按 "名:父" 登记；两种都要找得到。
            JObject Find(string name)
            {
                if (definitions.TryGetValue(name, out JObject exact))
                {
                    return exact;
                }

                foreach (KeyValuePair<string, JObject> pair in definitions)
                {
                    SplitIdentifier(pair.Key, out string child, out _);
                    if (child == name)
                    {
                        return pair.Value;
                    }
                }
                return null;
            }
        }

        /// <summary>"geometry.child:geometry.parent" 拆两半；没有冒号就是独立几何。</summary>
        private static void SplitIdentifier(string identifier, out string child, out string parent)
        {
            int colon = identifier.IndexOf(':');
            if (colon > 0 && colon + 1 < identifier.Length)
            {
                child = identifier[..colon];
                parent = identifier[(colon + 1)..];
                return;
            }

            child = identifier;
            parent = "";
        }

        private static void MergeDescription(JObject basis, JObject own)
        {
            if (own["description"] is not JObject ownDescription)
            {
                return;
            }

            if (basis["description"] is not JObject basisDescription)
            {
                basis["description"] = ownDescription.DeepClone();
                return;
            }

            basisDescription.Merge(ownDescription, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
        }

        private static void MergeBones(JObject basis, JObject own)
        {
            if (own["bones"] is not JArray ownBones)
            {
                return;
            }

            if (basis["bones"] is not JArray basisBones)
            {
                basis["bones"] = ownBones.DeepClone();
                return;
            }

            foreach (JToken token in ownBones)
            {
                if (token is not JObject overrides)
                {
                    continue;
                }

                string name = (string)overrides["name"] ?? "";
                JObject existing = null;
                foreach (JToken candidate in basisBones)
                {
                    if (candidate is JObject bone && (string)bone["name"] == name)
                    {
                        existing = bone;
                        break;
                    }
                }

                if (existing is null)
                {
                    basisBones.Add(overrides.DeepClone());
                    continue;
                }

                if ((bool?)overrides["reset"] == true)
                {
                    existing["neverRender"] = true;
                    continue;
                }

                existing.Merge(overrides, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
            }
        }

        private static GeoModel ReadGeometry(JObject geometry, string identifier, JObject source, string formatVersion,
            List<string> ignored, List<string> diagnostics)
        {
            CollectUnknown(geometry, [.. GeometryKeys, .. NotConsumedKeys], "geometry", ignored);
            foreach (string key in NotConsumedKeys)
            {
                if (geometry[key] is JToken value)
                {
                    int count = value is JArray array ? array.Count : 1;
                    ignored.Add("geometry." + key + "（" + count + " 项，不参与预览）");
                }
            }

            JObject description = geometry["description"] as JObject;
            if (description is not null)
            {
                CollectUnknown(description, DescriptionKeys, "description", ignored);
            }

            string identifierText = (string)description?["identifier"] ?? identifier;
            int textureWidth = (int?)description?["texture_width"] ?? ReadInt(geometry["texturewidth"]);
            int textureHeight = (int?)description?["texture_height"] ?? ReadInt(geometry["textureheight"]);
            if (textureWidth <= 0 || textureHeight <= 0)
            {
                diagnostics.Add("description.texture_width / texture_height 缺失或非正数，UV 无法换算成像素");
            }

            List<GeoBone> bones = [];
            if (geometry["bones"] is JArray boneArray)
            {
                for (int index = 0; index < boneArray.Count; index++)
                {
                    if (boneArray[index] is JObject boneToken)
                    {
                        bones.Add(ParseBone(boneToken, index, ignored, diagnostics));
                    }
                    else
                    {
                        diagnostics.Add("geometry.bones[" + index + "] 不是对象，已跳过");
                    }
                }
            }
            else
            {
                diagnostics.Add("geometry.bones 缺失，模型没有任何骨骼");
            }

            return new GeoModel(
                formatVersion,
                identifierText,
                textureWidth,
                textureHeight,
                [.. bones],
                new GeoParseReport([.. ignored], [.. diagnostics]),
                source);
        }

        private static GeoBone ParseBone(JObject token, int index, List<string> ignored, List<string> diagnostics)
        {
            string name = (string)token["name"] ?? "";
            string label = name.Length > 0 ? "bone " + name : "geometry.bones[" + index + "]";
            if (name.Length == 0)
            {
                diagnostics.Add(label + " 没有 name，会被当成无名骨骼");
            }

            CollectUnknown(token, BoneKeys, label, ignored);

            List<GeoCube> cubes = [];
            bool boneMirror = (bool?)token["mirror"] ?? false;
            if (token["cubes"] is JArray cubeArray)
            {
                for (int cubeIndex = 0; cubeIndex < cubeArray.Count; cubeIndex++)
                {
                    if (cubeArray[cubeIndex] is JObject cubeToken)
                    {
                        cubes.Add(ParseCube(cubeToken, label + ".cubes[" + cubeIndex + "]", boneMirror, ignored, diagnostics));
                    }
                    else
                    {
                        diagnostics.Add(label + ".cubes[" + cubeIndex + "] 不是对象，已跳过");
                    }
                }
            }

            return new GeoBone(
                name,
                (string)token["parent"] ?? "",
                ReadVector(token["pivot"]),
                ReadVector(token["rotation"]),
                [.. cubes],
                ToDouble(token["inflate"]),
                (bool?)token["neverRender"] ?? false);
        }

        private static GeoCube ParseCube(JObject token, string label, bool boneMirror, List<string> ignored, List<string> diagnostics)
        {
            CollectUnknown(token, CubeKeys, label, ignored);

            GeoVector size = ReadVector(token["size"]);
            if (size.IsZero)
            {
                diagnostics.Add(label + " 的 size 缺失或为零，立方体不可见");
            }

            GeoUv boxUv = GeoUv.Zero;
            List<GeoFaceUv> faceUvs = [];

            JToken uvToken = token["uv"];
            if (uvToken is JArray uvArray && uvArray.Count >= 2)
            {
                boxUv = ReadUv(uvToken);
            }
            else if (uvToken is JObject faceMap)
            {
                foreach (JProperty face in faceMap.Properties())
                {
                    if (face.Value is not JObject faceToken)
                    {
                        continue;
                    }

                    CollectUnknown(faceToken, FaceUvKeys, label + ".uv." + face.Name, ignored);
                    // 逐面 UV 是二维的 [u, v]，不能用读三元向量的 ReadVector：它会把两元素数组读成零。
                    faceUvs.Add(new GeoFaceUv(face.Name, ReadUv(faceToken["uv"]), ReadUvSize(faceToken["uv_size"])));

                    if (Array.IndexOf(FaceNames, face.Name) < 0)
                    {
                        diagnostics.Add(label + ".uv 里有认不出的面名：" + face.Name);
                    }
                }
            }
            else if (uvToken is not null)
            {
                diagnostics.Add(label + ".uv 既不是 [u,v] 也不是面映射，已忽略");
            }

            return new GeoCube(
                ReadVector(token["origin"]),
                size,
                ReadVector(token["pivot"]),
                ReadVector(token["rotation"]),
                ToDouble(token["inflate"]),
                (bool?)token["mirror"] ?? boneMirror,
                boxUv,
                ReadUvSize(token["uv_size"]),
                [.. faceUvs]);
        }

        /// <summary>旧式根：只认 format_version 与 geometry.* 两类键，别的照样进报告。</summary>
        private static void CollectLegacyRootUnknown(JObject root, List<string> ignored)
        {
            foreach (JProperty property in root.Properties())
            {
                if (property.Name == "format_version")
                {
                    continue;
                }
                if (property.Name.StartsWith("geometry.", StringComparison.Ordinal))
                {
                    continue;
                }
                ignored.Add("根." + property.Name + "（未识别，已原样保留）");
            }
        }

        /// <summary>把不认识的键记进报告。值本身已经在 <see cref="GeoModel.Source"/> 里，不会丢。</summary>
        private static void CollectUnknown(JObject token, string[] known, string label, List<string> ignored)
        {
            foreach (JProperty property in token.Properties())
            {
                if (Array.IndexOf(known, property.Name) < 0)
                {
                    ignored.Add(label + "." + property.Name + "（未识别，已原样保留）");
                }
            }
        }

        private static int ReadInt(JToken token)
        {
            if (token is null)
            {
                return 0;
            }
            try
            {
                return token.Value<int>();
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static GeoUv ReadUv(JToken token)
        {
            if (token is JArray array && array.Count >= 2)
            {
                return new GeoUv(ToDouble(array[0]), ToDouble(array[1]));
            }
            return GeoUv.Zero;
        }

        private static GeoUvSize ReadUvSize(JToken token)
        {
            if (token is JArray array && array.Count >= 2)
            {
                return new GeoUvSize(ToDouble(array[0]), ToDouble(array[1]));
            }
            return default;
        }

        private static GeoVector ReadVector(JToken token)
        {
            if (token is JArray array && array.Count >= 3)
            {
                return new GeoVector(ToDouble(array[0]), ToDouble(array[1]), ToDouble(array[2]));
            }
            return GeoVector.Zero;
        }

        private static double ToDouble(JToken token)
        {
            if (token is null)
            {
                return 0;
            }
            try
            {
                return token.Value<double>();
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }
}
