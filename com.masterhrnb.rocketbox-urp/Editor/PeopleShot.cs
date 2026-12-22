using System.IO;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RocketboxUrp.Editor
{
    /// <summary>
    /// Visual check: lines up 30 people (5 per role) and renders them. Run in -batchmode with graphics (not -nographics).
    ///   PEOPLE_SHOT=out.png Unity -batchmode -quit -projectPath . -executeMethod RocketboxUrp.Editor.PeopleShot.Run
    /// Image 1 = full body of 30 people (front row walking, back rows standing); image 2 (*_faces.png) = 10 face close-ups.
    /// The scene is not saved.
    /// </summary>
    public static class PeopleShot
    {
        public static void Run()
        {
            string outPath = System.Environment.GetEnvironmentVariable("PEOPLE_SHOT");
            if (string.IsNullOrEmpty(outPath)) outPath = Path.GetFullPath("RocketboxShots/people.png");
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            bool async = UnityEditor.EditorSettings.asyncShaderCompilation;
            UnityEditor.EditorSettings.asyncShaderCompilation = false;
            try
            {
                Shoot(outPath);
            }
            finally
            {
                UnityEditor.EditorSettings.asyncShaderCompilation = async; // do not leave ProjectSettings changed
            }
        }

        static void Shoot(string outPath)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.6f, 0.68f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.43f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.23f, 0.2f);
            RenderSettings.fog = false;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.6f;
            sun.color = new Color(1f, 0.95f, 0.88f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(35f, 25f, 0f);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(6f, 1f, 6f);
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            gm.SetColor("_BaseColor", new Color(0.42f, 0.41f, 0.39f));
            gm.SetFloat("_Smoothness", 0.1f);
            ground.GetComponent<Renderer>().sharedMaterial = gm;

            var root = new GameObject("People").transform;
            var kinds = (PersonKind[])System.Enum.GetValues(typeof(PersonKind));
            var people = new System.Collections.Generic.List<PersonLook>();
            int n = 0;
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 10; col++, n++)
                {
                    var kind = kinds[n % kinds.Length];
                    var p = PersonLook.Create(kind, 1000 + n * 17, root);
                    p.transform.SetPositionAndRotation(
                        new Vector3((col - 4.5f) * 0.95f + (row % 2) * 0.45f, 0f, row * 1.6f),
                        Quaternion.Euler(0f, 180f + (row == 0 ? 0f : (col % 3 - 1) * 20f), 0f));
                    p.SetMotion(row == 0 ? 1.3f : 0f);
                    people.Add(p);
                }
            for (int i = 0; i < 45; i++)
                foreach (var p in people) p.Simulate(1f / 30f);

            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.72f, 0.78f, 0.84f);
            cam.transform.position = new Vector3(0f, 1.5f, -8.2f);
            cam.transform.LookAt(new Vector3(0f, 0.95f, 1.6f));
            // render a few warm-up frames so shader variants are compiled (the editor draws placeholders meanwhile)
            for (int i = 0; i < 3; i++) Object.DestroyImmediate(Render(cam, 640, 320));
            Save(cam, 2400, 1200, outPath);

            // face close-ups: 10 people from the middle row, one at a time
            string facePath = Path.Combine(Path.GetDirectoryName(outPath), Path.GetFileNameWithoutExtension(outPath) + "_faces.png");
            var sheet = new Texture2D(320 * 10, 420, TextureFormat.RGB24, false);
            for (int i = 0; i < 10; i++)
            {
                var p = people[10 + i];
                foreach (var q in people) q.gameObject.SetActive(q == p);
                var animator = p.GetComponentInChildren<Animator>();
                var head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : p.transform;
                Vector3 f = p.transform.forward;
                Vector3 headPos = head == p.transform ? p.transform.position + Vector3.up * (p.Height - 0.1f) : head.position;
                cam.fieldOfView = 22f;
                cam.transform.position = headPos + f * 1.3f + Vector3.up * 0.02f;
                cam.transform.LookAt(headPos - Vector3.up * 0.12f);
                var tile = Render(cam, 320, 420);
                sheet.SetPixels32(320 * i, 0, 320, 420, tile.GetPixels32());
                Object.DestroyImmediate(tile);
            }
            File.WriteAllBytes(facePath, sheet.EncodeToPNG());
            Debug.Log($"[Rocketbox] shot {outPath} / {facePath}");
        }

        static void Save(Camera cam, int w, int h, string path)
        {
            var tex = Render(cam, w, h);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static Texture2D Render(Camera cam, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            return tex;
        }
    }
}
