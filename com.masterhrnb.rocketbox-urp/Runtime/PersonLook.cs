using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace RocketboxUrp
{
    /// <summary>Role of a person (affects body choice, walking speed and height).</summary>
    public enum PersonKind
    {
        Child,
        Student,
        OfficeWorker,
        Homemaker,
        Adult,
        Elderly, // walks slowly
    }

    /// <summary>
    /// Look of one person (mesh, colors, animation). Movement code (crowd systems etc.) only talks to this.
    /// Bodies come from the Rocketbox catalog (Resources/RocketboxCatalog, Humanoid). Without a catalog a
    /// placeholder figure (capsule and sphere) is built.
    /// Colors: hair and clothes are tinted through the URP Lit detail map (only where the mask is set).
    /// The same seed gives the same look. Height and hair rules come from <see cref="PeopleStyle.Current"/>.
    /// Animation: idle and walk are blended by speed with Playables (0.25 s). Walk playback rate = speed /
    /// natural clip speed, so feet do not slide. Root motion is not used.
    /// Conventions: the transform origin is at the soles (ground height), forward is +Z, no Collider.
    /// </summary>
    public class PersonLook : MonoBehaviour
    {
        /// <summary>Height (m).</summary>
        public float Height { get; protected set; } = 1.7f;

        /// <summary>Name of the body used (Rocketbox name, or "Placeholder").</summary>
        public string BodyName { get; private set; } = "Placeholder";

        /// <summary>Natural speed of the walk clip for this body (m/s, scaled). Walking at this speed plays at rate 1.</summary>
        public float NaturalWalkSpeed { get; private set; } = 1.3f;

        /// <summary>Current walk weight (0 = idle, 1 = walk).</summary>
        public float WalkWeight { get; private set; }

        /// <summary>Current walk playback rate (1 = original).</summary>
        public float WalkRate { get; private set; } = 1f;

        /// <summary>Current detail level (value passed to SetDetail).</summary>
        public int DetailLevel { get; private set; }

        /// <summary>Whether a gesture is playing.</summary>
        public bool GesturePlaying => gestureTarget > 0f;

        /// <summary>Length (s) of the last gesture started.</summary>
        public float GestureLength { get; private set; }

        /// <summary>Palette indices for hair and clothes (for inspection; -1 for the placeholder).</summary>
        public int HairIndex { get; private set; } = -1;

        public int ClothIndex { get; private set; } = -1;

        /// <summary>Renderers (for inspection).</summary>
        public IReadOnlyList<Renderer> Renderers => renderers;

        /// <summary>Create a person as a child of parent. The same seed gives the same look.</summary>
        public static PersonLook Create(PersonKind kind, int seed, Transform parent)
        {
            var go = new GameObject($"Look_{kind}_{seed}");
            go.transform.SetParent(parent, false);
            var look = go.AddComponent<PersonLook>();
            var cat = PeopleCatalog.Load();
            if (cat == null || !look.BuildRocketbox(cat, kind, seed)) look.BuildPlaceholder(kind, seed);
            return look;
        }

        /// <summary>Set the ground speed (m/s). 0 means stand (idle). Safe to call every frame.</summary>
        public virtual void SetMotion(float speed) => targetSpeed = Mathf.Max(0f, speed);

        /// <summary>Detail level. 0 = near (animate every frame), 1 = mid (animate every 3rd frame, no shadows), 2 = far (hidden, not animated).</summary>
        public virtual void SetDetail(int level)
        {
            level = Mathf.Clamp(level, 0, 2);
            DetailLevel = level;
            foreach (var r in renderers)
            {
                r.enabled = level < 2;
                r.shadowCastingMode = level == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            if (graph.IsValid() && !manualOnly) graph.SetTimeUpdateMode(level == 0 ? DirectorUpdateMode.GameTime : DirectorUpdateMode.Manual);
        }

        /// <summary>Show or hide.</summary>
        public virtual void SetVisible(bool on) => gameObject.SetActive(on);

        /// <summary>Turn the head towards a world position; null stops. Up to 70 degrees yaw and 35 degrees pitch (neck and head). Only at detail 0.</summary>
        public void SetLookAt(Vector3? worldTarget) => lookTarget = worldTarget;

        /// <summary>
        /// Play an in-place gesture (blended over idle in 0.3 s). Talk loops until StopGesture; the others play once.
        /// Call only while standing. During Turn180 the caller rotates the transform 180 degrees left over GestureLength.
        /// </summary>
        public void PlayGesture(PersonGesture gesture)
        {
            if (!graph.IsValid() || catalog == null) return;
            var clip = catalog.Clip(gesture, female);
            if (clip == null) return;
            DropGesture();
            gesturePlayable = AnimationClipPlayable.Create(graph, clip);
            gesturePlayable.SetApplyFootIK(true);
            graph.Connect(gesturePlayable, 0, mixer, 2);
            gestureLoop = gesture == PersonGesture.Talk;
            GestureLength = clip.length;
            gestureTarget = 1f;
        }

        /// <summary>Stop the gesture (back to idle in 0.3 s).</summary>
        public void StopGesture() => gestureTarget = 0f;

        /// <summary>Advance manually by dt seconds (editor tests and screenshots; in play mode Update does this).</summary>
        public void Simulate(float dt)
        {
            if (!graph.IsValid()) return;
            if (!manualOnly)
            {
                manualOnly = true;
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // pose even without a camera
            }
            Step(dt);
            graph.Evaluate(dt);
            if (DetailLevel == 0) ApplyLookAt(dt);
        }

        // ---- internals ----

        const float BlendTime = 0.25f;
        const float GestureBlendTime = 0.3f;
        const int ThinFrames = 3;

        static readonly Dictionary<(Material, int, int), Material> MaterialCache = new();

        readonly List<Renderer> renderers = new();
        PeopleCatalog catalog;
        bool female;
        Animator animator;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable walkPlayable;
        AnimationClipPlayable gesturePlayable;
        float targetSpeed;
        float gestureWeight;
        float gestureTarget;
        bool gestureLoop;
        bool manualOnly;
        int frameOffset;
        float pendingDt;
        Vector3? lookTarget;
        Vector3 lastLook;
        float lookWeight;
        Transform headBone;
        Transform neckBone;

        bool BuildRocketbox(PeopleCatalog cat, PersonKind kind, int seed)
        {
            var rnd = new System.Random(unchecked(seed * 7919 + (int)kind * 104729));
            var list = new List<PeopleCatalog.Body>();
            foreach (var b in cat.bodies)
            {
                if (b.model == null || b.kinds == null || System.Array.IndexOf(b.kinds, kind) < 0) continue;
                list.Add(b);
            }
            if (list.Count == 0) return false;
            var body = list[rnd.Next(list.Count)];
            catalog = cat;
            female = body.female;
            BodyName = body.name;

            var model = Instantiate(body.model, transform, false);
            model.name = body.name;
            var style = PeopleStyle.Current ?? PeopleStyle.Default;
            float scale = style.ScaleFor(kind, body.female, body.height, rnd);
            model.transform.localScale = Vector3.one * scale;
            Height = body.height * scale;

            // Colors: hair and clothing palette indices, slight skin brightness variation
            HairIndex = style.PickHair(kind, body.grayHair, rnd);
            ClothIndex = rnd.Next(PeoplePalette.ClothCount);
            int skin = 96 + rnd.Next(9);
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMaterials.Length == 0) continue;
                var mats = smr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    // RocketboxSetup remapped the FBX materials to URP Lit (names end in _body, _head, _hair).
                    // Variants (gray hair, uniform) share the FBX, so materials are swapped by name.
                    string n = mats[i] != null ? mats[i].name : "";
                    if (n.EndsWith("_body")) mats[i] = Tinted(body.body, body.uniform ? 0 : PeoplePalette.ClothFirst + ClothIndex, skin);
                    else if (n.EndsWith("_head")) mats[i] = Tinted(body.head, HairIndex, skin);
                    else if ((n.EndsWith("_hair") || n.EndsWith("_opacity")) && body.hair != null) mats[i] = Tinted(body.hair, HairIndex, -1);
                }
                smr.sharedMaterials = mats;
                smr.updateWhenOffscreen = false;
                smr.skinnedMotionVectors = false;
                smr.quality = SkinQuality.Bone4;
                smr.lightProbeUsage = LightProbeUsage.Off;
                smr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderers.Add(smr);
            }

            animator = model.GetComponent<Animator>();
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return true;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            animator.runtimeAnimatorController = null;
            headBone = animator.GetBoneTransform(HumanBodyBones.Head);
            neckBone = animator.GetBoneTransform(HumanBodyBones.Neck);

            bool slow = kind == PersonKind.Elderly;
            var walk = slow ? (female ? cat.walkSlowF : cat.walkSlowM) : (female ? cat.walkF : cat.walkM);
            if (walk == null) walk = female ? cat.walkF : cat.walkM; // slow walk not imported
            var idle = female ? cat.idleF : cat.idleM;
            if (walk == null || idle == null) return true;

            graph = PlayableGraph.Create($"Person_{seed}");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(graph, "Look", animator);
            mixer = AnimationMixerPlayable.Create(graph, 3);
            var idlePlayable = AnimationClipPlayable.Create(graph, idle);
            walkPlayable = AnimationClipPlayable.Create(graph, walk);
            idlePlayable.SetApplyFootIK(true);
            walkPlayable.SetApplyFootIK(true);
            // desynchronize people
            idlePlayable.SetTime(rnd.NextDouble() * idle.length);
            walkPlayable.SetTime(rnd.NextDouble() * walk.length);
            graph.Connect(idlePlayable, 0, mixer, 0);
            graph.Connect(walkPlayable, 0, mixer, 1);
            mixer.SetInputWeight(0, 1f);
            output.SetSourcePlayable(mixer);
            // Humanoid averageSpeed is divided by humanScale, so multiply it back
            NaturalWalkSpeed = Mathf.Max(0.2f, walk.averageSpeed.z) * animator.humanScale * scale;
            frameOffset = rnd.Next(ThinFrames);
            graph.Play();
            graph.Evaluate(0f);
            return true;
        }

        /// <summary>Tinted material (shared per combination). palette = table index, skin = brightness x100 (-1 = hair cards).</summary>
        static Material Tinted(Material src, int palette, int skin)
        {
            var key = (src, palette, skin);
            if (MaterialCache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(src) { name = $"{src.name}_{palette}_{skin}" };
            if (skin < 0)
            {
                // hair cards are all hair: multiply the base color (SetColor takes sRGB values)
                var f = PeoplePalette.HairFactor(palette);
                m.SetColor("_BaseColor", new Color(Mathf.LinearToGammaSpace(f.r), Mathf.LinearToGammaSpace(f.g), Mathf.LinearToGammaSpace(f.b), 1f));
            }
            else
            {
                m.SetTextureScale("_DetailAlbedoMap", Vector2.zero);
                m.SetTextureOffset("_DetailAlbedoMap", PeoplePalette.Uv(palette));
                float s = Mathf.LinearToGammaSpace(skin / 100f);
                m.SetColor("_BaseColor", new Color(s, s, s, 1f));
            }
            MaterialCache[key] = m;
            return m;
        }

        void Step(float dt)
        {
            bool walking = targetSpeed > 0.05f;
            WalkWeight = Mathf.MoveTowards(WalkWeight, walking ? 1f : 0f, dt / BlendTime);
            if (walking) WalkRate = Mathf.Clamp(targetSpeed / Mathf.Max(0.1f, NaturalWalkSpeed), 0.4f, 2.2f);
            walkPlayable.SetSpeed(WalkRate);

            if (gesturePlayable.IsValid())
            {
                if (!gestureLoop && gestureTarget > 0f && gesturePlayable.GetTime() >= GestureLength - GestureBlendTime) gestureTarget = 0f;
                gestureWeight = Mathf.MoveTowards(gestureWeight, gestureTarget, dt / GestureBlendTime);
                if (gestureWeight <= 0f && gestureTarget <= 0f) DropGesture();
            }
            else gestureWeight = 0f;

            float g = gestureWeight;
            mixer.SetInputWeight(0, (1f - WalkWeight) * (1f - g));
            mixer.SetInputWeight(1, WalkWeight * (1f - g));
            mixer.SetInputWeight(2, g);
        }

        void DropGesture()
        {
            if (!gesturePlayable.IsValid()) return;
            graph.Disconnect(mixer, 2);
            gesturePlayable.Destroy();
        }

        void Update()
        {
            if (!graph.IsValid() || manualOnly) return;
            float dt = Time.deltaTime;
            if (DetailLevel == 0)
            {
                Step(dt); // the PlayableGraph (GameTime) poses everyone in Unity's animation update
                return;
            }
            if (DetailLevel >= 2) return;
            // mid detail: advance once every 3 frames (offset per person)
            pendingDt += dt;
            if ((Time.frameCount + frameOffset) % ThinFrames != 0) return;
            Step(pendingDt);
            graph.Evaluate(pendingDt);
            pendingDt = 0f;
        }

        void LateUpdate()
        {
            if (DetailLevel == 0 && !manualOnly) ApplyLookAt(Time.deltaTime);
        }

        void ApplyLookAt(float dt)
        {
            lookWeight = Mathf.MoveTowards(lookWeight, lookTarget.HasValue ? 1f : 0f, dt / 0.4f);
            if (lookWeight <= 0f || headBone == null) return;
            if (lookTarget.HasValue) lastLook = lookTarget.Value;
            Vector3 dir = lastLook - headBone.position;
            if (dir.sqrMagnitude < 1e-4f) return;
            // direction relative to the body; neck takes 40 %, head 60 %
            Vector3 local = transform.InverseTransformDirection(dir.normalized);
            float yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -70f, 70f);
            float pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg, -35f, 35f);
            var turn = Quaternion.AngleAxis(yaw * lookWeight, transform.up) * Quaternion.AngleAxis(pitch * lookWeight, transform.right);
            if (neckBone != null) neckBone.rotation = Quaternion.Slerp(Quaternion.identity, turn, 0.4f) * neckBone.rotation;
            headBone.rotation = Quaternion.Slerp(Quaternion.identity, turn, neckBone != null ? 0.6f : 1f) * headBone.rotation;
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }

        void BuildPlaceholder(PersonKind kind, int seed)
        {
            var rnd = new System.Random(seed);
            Height = kind switch
            {
                PersonKind.Child => 1.3f,
                PersonKind.Elderly => 1.55f,
                _ => 1.6f + (float)rnd.NextDouble() * 0.2f,
            };
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(transform, false);
            float bodyH = Height * 0.85f;
            body.transform.localScale = new Vector3(0.4f, bodyH * 0.5f, 0.3f);
            body.transform.localPosition = new Vector3(0f, bodyH * 0.5f, 0f);
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            DestroyImmediate(head.GetComponent<Collider>());
            head.transform.SetParent(transform, false);
            head.transform.localScale = Vector3.one * 0.22f;
            head.transform.localPosition = new Vector3(0f, Height - 0.11f, 0.02f);
            renderers.Add(body.GetComponent<Renderer>());
            renderers.Add(head.GetComponent<Renderer>());
        }
    }
}
