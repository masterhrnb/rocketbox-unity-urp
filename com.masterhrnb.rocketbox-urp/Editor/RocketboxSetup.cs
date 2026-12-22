using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RocketboxUrp.Editor
{
    /// <summary>
    /// Builds URP Lit materials, the tint palette and the catalog (Resources/RocketboxCatalog.asset) from the Rocketbox
    /// avatars found under <see cref="RocketboxPaths.Root"/>/Avatars. Idempotent: running it again gives the same result.
    ///   Unity -batchmode -quit -projectPath . -executeMethod RocketboxUrp.Editor.RocketboxSetup.Run
    /// Materials: body and head get the palette as a detail map (mask = clothes / hair). Hair cards use alpha clip and
    /// are two-sided. No specular map; smoothness is constant.
    /// </summary>
    public static class RocketboxSetup
    {
        /// <summary>Role suggestions for well-known Rocketbox avatars. Others get roles from their name (see GuessKinds).</summary>
        public static readonly Dictionary<string, PersonKind[]> KnownKinds = new()
        {
            ["Business_Male_02"] = new[] { PersonKind.OfficeWorker },
            ["Business_Male_03"] = new[] { PersonKind.OfficeWorker },
            ["Business_Female_03"] = new[] { PersonKind.OfficeWorker, PersonKind.Homemaker },
            ["Business_Female_04"] = new[] { PersonKind.OfficeWorker },
            ["Male_Adult_09"] = new[] { PersonKind.Adult },
            ["Male_Adult_10"] = new[] { PersonKind.Student, PersonKind.Adult },
            ["Male_Adult_02"] = new[] { PersonKind.Adult, PersonKind.Homemaker, PersonKind.Student },
            ["Male_Adult_03"] = new[] { PersonKind.Elderly },
            ["Business_Male_07"] = new[] { PersonKind.Elderly },
            ["Female_Adult_03"] = new[] { PersonKind.Student, PersonKind.Adult },
            ["Female_Adult_11"] = new[] { PersonKind.Adult },
            ["Sports_Female_02"] = new[] { PersonKind.Adult, PersonKind.Student },
            ["Female_Adult_05"] = new[] { PersonKind.Homemaker, PersonKind.Adult },
            ["Female_Adult_14"] = new[] { PersonKind.Homemaker },
            ["Female_Adult_12"] = new[] { PersonKind.Student, PersonKind.Adult },
            ["Female_Adult_02"] = new[] { PersonKind.Homemaker },
        };

        /// <summary>Avatars whose original hair is gray / white (or bald).</summary>
        public static readonly HashSet<string> GrayHaired = new() { "Male_Adult_03", "Business_Male_07" };

        [MenuItem("Tools/Rocketbox URP/Build Materials and Catalog")]
        public static void Run()
        {
            string avatars = RocketboxPaths.Root + "/Avatars";
            if (!Directory.Exists(avatars))
            {
                Debug.LogError($"[Rocketbox] No avatars folder: {avatars} (run tools/prepare_rocketbox.py first, or set the root in ProjectSettings/RocketboxUrpSettings.json)");
                return;
            }
            Directory.CreateDirectory(RocketboxPaths.MaterialDir);
            Directory.CreateDirectory(Path.GetDirectoryName(RocketboxPaths.CatalogPath));
            var palette = WritePalette();

            var cat = AssetDatabase.LoadAssetAtPath<PeopleCatalog>(RocketboxPaths.CatalogPath);
            bool isNew = cat == null;
            if (isNew) cat = ScriptableObject.CreateInstance<PeopleCatalog>();

            var list = new List<PeopleCatalog.Body>();
            foreach (string dir in Directory.GetDirectories(avatars).OrderBy(d => d, System.StringComparer.Ordinal))
            {
                string name = Path.GetFileName(dir);
                bool female = name.Contains("Female");
                bool child = name.Contains("Child");
                bool gray = GrayHaired.Contains(name);
                list.Add(MakeBody(name, female, child, gray, GuessKinds(name, child, gray), "", palette));
                // Optional variants made by prepare_rocketbox.py --example-recolor
                if (HasTexture(dir, "_head_color_gray.jpg"))
                    list.Add(MakeBody(name, female, child, true, new[] { PersonKind.Elderly }, "gray", palette));
                if (HasTexture(dir, "_body_color_uniform.jpg"))
                {
                    var uni = MakeBody(name, female, child, false, new[] { PersonKind.Student }, "uniform", palette);
                    if (uni != null) uni.uniform = true;
                    list.Add(uni);
                }
            }
            cat.bodies = list.Where(b => b != null).ToArray();

            cat.walkM = Clip("m_walk_neutral");
            cat.walkF = Clip("f_walk_neutral");
            cat.walkSlowM = Clip("m_walk_slow_01");
            cat.walkSlowF = Clip("f_walk_slow_01");
            cat.idleM = Clip("m_idle_neutral_01");
            cat.idleF = Clip("f_idle_neutral_02");
            cat.talkM = Clip("m_gestic_talk_neutral_01");
            cat.talkF = Clip("f_gestic_talk_neutral_01");
            cat.listenM = Clip("m_gestic_listen_accept_01");
            cat.listenF = Clip("f_gestic_listen_accept_01");
            cat.waveM = Clip("m_wave_01");
            cat.waveF = Clip("f_wave_01");
            cat.turnM = Clip("m_turn_left_180");
            cat.turnF = Clip("f_turn_left_180");
            cat.palette = palette;

            if (isNew) AssetDatabase.CreateAsset(cat, RocketboxPaths.CatalogPath);
            EditorUtility.SetDirty(cat);
            AssetDatabase.SaveAssets();
            var clips = new[] { cat.walkM, cat.walkF, cat.walkSlowM, cat.walkSlowF, cat.idleM, cat.idleF, cat.talkM, cat.talkF, cat.listenM, cat.listenF, cat.waveM, cat.waveF, cat.turnM, cat.turnF };
            Debug.Log($"[Rocketbox] Catalog {RocketboxPaths.CatalogPath}: bodies {cat.bodies.Length}, clips {clips.Count(c => c != null)}/{clips.Length}");
        }

        /// <summary>Roles from the avatar name when it is not in <see cref="KnownKinds"/>.</summary>
        public static PersonKind[] GuessKinds(string name, bool child, bool gray)
        {
            if (KnownKinds.TryGetValue(name, out var k)) return k;
            if (child) return new[] { PersonKind.Child };
            if (gray) return new[] { PersonKind.Elderly };
            if (name.StartsWith("Business_")) return new[] { PersonKind.OfficeWorker };
            return new[] { PersonKind.Adult, PersonKind.Student };
        }

        static bool HasTexture(string dir, string suffix) =>
            Directory.Exists(dir + "/Textures") && Directory.GetFiles(dir + "/Textures", "*" + suffix).Length > 0;

        static Texture2D WritePalette()
        {
            var tex = new Texture2D(PeoplePalette.Size, PeoplePalette.Size, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(PeoplePalette.Pixels().Select(c => (Color32)c).ToArray());
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            string path = RocketboxPaths.PalettePath;
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(png))
            {
                File.WriteAllBytes(path, png);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static AnimationClip Clip(string name) =>
            AssetDatabase.LoadAllAssetsAtPath($"{RocketboxPaths.Root}/Animations/{name}.fbx").OfType<AnimationClip>().FirstOrDefault(c => c.name == name);

        static PeopleCatalog.Body MakeBody(string name, bool female, bool child, bool gray, PersonKind[] kinds, string variant, Texture2D palette)
        {
            string dir = $"{RocketboxPaths.Root}/Avatars/{name}";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{dir}/{name}.fbx");
            if (model == null)
            {
                Debug.LogError($"[Rocketbox] Missing: {dir}/{name}.fbx");
                return null;
            }
            string colorFile = Directory.Exists(dir + "/Textures") ? Directory.GetFiles(dir + "/Textures", "*_body_color.jpg").Select(Path.GetFileName).FirstOrDefault() : null;
            if (colorFile == null)
            {
                Debug.LogError($"[Rocketbox] No *_body_color.jpg in {dir}/Textures (run tools/prepare_rocketbox.py)");
                return null;
            }
            string pre = colorFile.Split('_')[0];
            Texture2D T(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/Textures/{file}");
            Texture2D Either(string a, string b) => File.Exists($"{dir}/Textures/{a}") ? T(a) : T(b);
            string suffix = variant == "gray" ? "_gray" : "";
            string bodySuffix = variant == "uniform" ? "_uniform" : "";
            string matName = name + (variant == "" ? "" : "_" + char.ToUpperInvariant(variant[0]) + variant[1..]);

            var body = LitMaterial($"{matName}_body", Either($"{pre}_body_color{bodySuffix}.jpg", $"{pre}_body_color.jpg"), T($"{pre}_body_normal.jpg"), 0.22f);
            SetDetail(body, T($"{pre}_body_mask.png"), palette, PeoplePalette.ClothFirst);
            var head = LitMaterial($"{matName}_head", Either($"{pre}_head_color{suffix}.jpg", $"{pre}_head_color.jpg"), T($"{pre}_head_normal.jpg"), 0.30f);
            SetDetail(head, T($"{pre}_head_mask.png"), palette, 0);
            Material hair = null;
            var op = Either($"{pre}_opacity_color{suffix}.png", $"{pre}_opacity_color.png");
            if (op != null)
            {
                hair = LitMaterial($"{matName}_hair", op, null, 0.18f);
                hair.SetFloat("_AlphaClip", 1f);
                hair.SetFloat("_Cutoff", 0.4f);
                hair.EnableKeyword("_ALPHATEST_ON");
                hair.SetFloat("_Cull", (float)CullMode.Off);
                hair.SetOverrideTag("RenderType", "TransparentCutout");
                hair.renderQueue = (int)RenderQueue.AlphaTest;
                hair.SetFloat("_ReceiveShadows", 1f);
                EditorUtility.SetDirty(hair);
            }

            if (variant == "") Remap($"{dir}/{name}.fbx", body, head, hair);
            float height = MeasureHeight(model, Clip(female ? "f_idle_neutral_02" : "m_idle_neutral_01"));
            return new PeopleCatalog.Body
            {
                name = matName,
                model = model,
                body = body,
                head = head,
                hair = hair,
                female = female,
                child = child,
                grayHair = gray,
                height = height,
                kinds = kinds,
            };
        }

        /// <summary>Replace the FBX's embedded materials (f002_body etc.) with the URP Lit ones (kept in the import settings).</summary>
        static void Remap(string fbx, Material body, Material head, Material hair)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
            bool changed = false;
            foreach (var src in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Material>().Select(m => m.name).Distinct().ToList())
            {
                var dst = src.EndsWith("_body") ? body : src.EndsWith("_head") ? head : src.EndsWith("_opacity") ? hair : null;
                if (dst == null) continue;
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), src);
                if (mi.GetExternalObjectMap().TryGetValue(id, out var cur) && cur == dst) continue;
                mi.AddRemap(id, dst);
                changed = true;
            }
            if (changed) mi.SaveAndReimport();
        }

        static Material LitMaterial(string name, Texture2D baseMap, Texture2D normal, float smoothness)
        {
            string path = $"{RocketboxPaths.MaterialDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (m == null)
            {
                m = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            m.SetTexture("_BaseMap", baseMap);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SpecularHighlights", 1f);
            m.SetFloat("_EnvironmentReflections", 1f);
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            m.enableInstancing = false;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void SetDetail(Material m, Texture2D mask, Texture2D palette, int index)
        {
            if (mask == null) return;
            m.SetTexture("_DetailMask", mask);
            m.SetTexture("_DetailAlbedoMap", palette);
            m.SetFloat("_DetailAlbedoMapScale", 1f);
            m.SetTextureScale("_DetailAlbedoMap", Vector2.zero);
            m.SetTextureOffset("_DetailAlbedoMap", PeoplePalette.Uv(index));
            m.EnableKeyword("_DETAIL_MULX2");
            EditorUtility.SetDirty(m);
        }

        /// <summary>Original height (m): mesh height in the first frame of the idle clip (the Humanoid standing pose).</summary>
        static float MeasureHeight(GameObject model, AnimationClip idle)
        {
            var go = Object.Instantiate(model);
            try
            {
                if (idle != null) idle.SampleAnimation(go, 0f);
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var mesh = new Mesh();
                    smr.BakeMesh(mesh, false);
                    foreach (var v in mesh.vertices)
                    {
                        float y = smr.transform.TransformPoint(v).y;
                        lo = Mathf.Min(lo, y);
                        hi = Mathf.Max(hi, y);
                    }
                    Object.DestroyImmediate(mesh);
                }
                return hi - lo;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
